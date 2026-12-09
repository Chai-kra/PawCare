using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using PawCare.Models;
using Stripe;
using Stripe.Checkout;

namespace PawCare.Services;

// Payment flow for product orders placed through the cart. Kept separate from
// PaymentService, which handles appointment (service booking) payments.
public class OrderService(Database db, ILogger<OrderService> logger, IEmailService mail,
    LinkGenerator links, IHttpContextAccessor http)
{
    // Creates the Stripe Checkout page for a pending order and stores its session id.
    public async Task<string> CreateCheckoutAsync(Order order, string? email, string returnUrl)
    {
        var lineItems = order.Items.Select(i => new SessionLineItemOptions
        {
            Quantity = i.Qty,
            PriceData = new SessionLineItemPriceDataOptions
            {
                Currency = "myr",
                UnitAmount = (long)(i.UnitPrice * 100),   // Stripe takes the amount in cents
                ProductData = new SessionLineItemPriceDataProductDataOptions { Name = i.Name }
            }
        }).ToList();

        var session = await new SessionService().CreateAsync(new SessionCreateOptions
        {
            Mode = "payment",
            ClientReferenceId = order.Id,
            CustomerEmail = email,
            SuccessUrl = returnUrl + "?paid=true",
            CancelUrl = returnUrl,
            ExpiresAt = DateTime.UtcNow.AddMinutes(31),
            LineItems = lineItems,
            Metadata = new Dictionary<string, string>
            {
                ["kind"] = "order",
                ["orderId"] = order.Id
            }
        });

        order.StripeSessionId = session.Id;
        await db.SaveChangesAsync();
        return session.Url;
    }

    // Called by the webhook after a successful order payment. Safe to run twice.
    public async Task MarkOrderPaidAsync(string sessionId, string? paymentIntentId)
    {
        var order = await db.Orders.Include(o => o.Items).ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(x => x.StripeSessionId == sessionId);
        if (order == null || order.Status != OrderStatus.Pending) return;

        // Re-check stock before fulfilling; a product may have sold out since checkout.
        foreach (var item in order.Items)
        {
            if (item.Product == null || item.Product.Stock < item.Qty)
            {
                logger.LogWarning("Order {OrderId} cannot be fulfilled: product {ProductId} is short on stock.",
                    order.Id, item.ProductId);
                order.Status = OrderStatus.Failed;
                await db.SaveChangesAsync();
                return;
            }
        }

        foreach (var item in order.Items)
        {
            item.Product!.Stock -= item.Qty;
        }

        order.Status = OrderStatus.Paid;
        order.PaidAt = DateTime.Now;
        order.StripePaymentIntentId = paymentIntentId;
        await db.SaveChangesAsync();

        await SendConfirmationEmailAsync(order);
    }

    // Called when the customer returns to the receipt page after payment.
    // Checks the Stripe session and, if it is already paid, confirms the order
    // immediately (same idempotent fulfilment as the webhook). The webhook stays
    // as a backup for cases where the customer never returns to the site.
    public async Task ReconcileAsync(Order order)
    {
        if (order == null || order.Status != OrderStatus.Pending) return;
        if (string.IsNullOrEmpty(order.StripeSessionId)) return;

        try
        {
            var session = await new SessionService().GetAsync(order.StripeSessionId);
            if (session.PaymentStatus == "paid")
            {
                await MarkOrderPaidAsync(session.Id, session.PaymentIntentId);
            }
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Could not reconcile order {OrderId}.", order.Id);
        }
    }

    private async Task SendConfirmationEmailAsync(Order order)
    {
        try
        {
            var customer = await db.Customers.Where(c => c.Id == order.CustomerId)
                .Select(c => new { c.Name, c.Email }).FirstAsync();

            var lines = string.Join(Environment.NewLine,
                order.Items.Select(i => $"  - {i.Name} x{i.Qty}  RM {(i.UnitPrice * i.Qty):0.00}"));

            var link = http.HttpContext is { } ctx
                ? links.GetUriByAction(ctx, "Details", "Order", new { id = order.Id })
                : null;

            var body = $"""
                Dear {customer.Name},

                Thank you! Your order is confirmed.

                Order No : {order.Id}
                Items:
                {lines}
                Total    : RM {order.TotalAmount:0.00}

                {(link != null ? "View your order (login required): " + link : "")}

                PawCare Team
                """;

            await mail.SendAsync(customer.Email, $"PawCare order confirmed - {order.Id}", body);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not send order confirmation for order {OrderId}.", order.Id);
        }
    }
}

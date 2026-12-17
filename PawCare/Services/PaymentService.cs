using Microsoft.AspNetCore.Routing; //add
using Microsoft.EntityFrameworkCore;
using PawCare.Models;
using Stripe;
using Stripe.Checkout;

namespace PawCare.Services;

public class PaymentService(Database db, ILogger<PaymentService> logger, IEmailService mail, LinkGenerator links, IHttpContextAccessor http)
{
    // Creates the Stripe Checkout page for an unpaid appointment and returns its URL.
    public async Task<string> CreateCheckoutAsync(Appointment a, string packageName, string? email, string returnUrl)
    {
        var session = await new SessionService().CreateAsync(new SessionCreateOptions
        {
            Mode = "payment",
            ClientReferenceId = a.Id,
            CustomerEmail = email,
            SuccessUrl = returnUrl + "?paid=true",
            CancelUrl = returnUrl,
            ExpiresAt = DateTime.UtcNow.AddMinutes(31),   // Stripe minimum is 30 min
            LineItems =
            [
                new SessionLineItemOptions
                {
                    Quantity = 1,
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = "myr",
                        UnitAmount = (long)(a.Price * 100),   // in cents
                        ProductData = new SessionLineItemPriceDataProductDataOptions { Name = packageName }
                    }
                }
            ],
            Metadata = new Dictionary<string, string> { ["appointmentId"] = a.Id }
        });

        db.Payments.Add(new Payment
        {
            Id = await NextIdAsync(),
            AppointmentId = a.Id,
            StripeSessionId = session.Id,
            Amount = a.Price
        });
        await db.SaveChangesAsync();
        return session.Url;
    }

    // Called by the webhook. Safe to run twice (Stripe retries).
    public async Task MarkPaidAsync(string sessionId, string? paymentIntentId)
    {
        var p = await db.Payments.Include(x => x.Appointments)
            .FirstOrDefaultAsync(x => x.StripeSessionId == sessionId);
        if (p == null || p.Status != PaymentStatus.Pending) return;

        var a = p.Appointments;
        p.Status = PaymentStatus.Paid;
        p.PaidAt = DateTime.Now;
        p.StripePaymentIntentId = paymentIntentId;

        // The Stripe page can outlive the 15-minute hold, so make sure the slot is still ours.
        var slotTaken = await db.Appointments.AnyAsync(x => x.Id != a.Id
            && x.StaffId == a.StaffId
            && x.StartTime < a.EndTime && x.EndTime > a.StartTime
            && (x.Status == AppointmentStatus.Confirmed || x.Status == AppointmentStatus.Completed));

        if (a.Status == AppointmentStatus.PendingPayment && !slotTaken)
        {
            a.Status = AppointmentStatus.Confirmed;
            await db.SaveChangesAsync();
            await SendReceiptEmailAsync(p.Id, a.Id);
        }
        else
        {
            // Cancelled meanwhile, or someone else got the slot: give the money back.
            await db.SaveChangesAsync();
            await RefundAsync(p);
            logger.LogWarning("Payment {Id} refunded automatically; appointment {Appt} no longer available.", p.Id, a.Id);
        }
    }

    // Called when the customer cancels: refund if paid, close the Stripe page if not.
    public async Task HandleCancellationAsync(string appointmentId)
    {
        var list = await db.Payments
            .Where(p => p.AppointmentId == appointmentId
                     && (p.Status == PaymentStatus.Paid || p.Status == PaymentStatus.Pending))
            .ToListAsync();

        foreach (var p in list)
        {
            if (p.Status == PaymentStatus.Paid)
            {
                await RefundAsync(p);
            }
            else
            {
                try { await new SessionService().ExpireAsync(p.StripeSessionId); }
                catch (StripeException ex) { logger.LogWarning(ex, "Could not expire session {S}", p.StripeSessionId); }
                p.Status = PaymentStatus.Failed;
                await db.SaveChangesAsync();
            }
        }
    }

    private async Task RefundAsync(Payment p)
    {
        if (string.IsNullOrEmpty(p.StripePaymentIntentId)) return;
        await new RefundService().CreateAsync(new RefundCreateOptions { PaymentIntent = p.StripePaymentIntentId });
        p.Status = PaymentStatus.Refunded;
        await db.SaveChangesAsync();
        // Step 5 hook: reverse loyalty points here if they were awarded.
    }

    public async Task<bool> SendReceiptEmailAsync(string paymentId, string appointmentId)
    {
        try
        {
            var d = await db.Appointments.Where(x => x.Id == appointmentId).Select(x => new
            {
                x.StartTime,
                x.EndTime,
                x.Price,
                Customer = x.Customers.Name,
                x.Customers.Email,
                Pet = x.Pets.Name,
                Staff = x.Staffs.Name,
                Service = x.ServicePackages.Name,
                x.ServicePackages.Duration
            }).FirstAsync();

            var link = http.HttpContext is { } ctx ? links.GetUriByAction(ctx, "Receipt", "Booking", new { id = appointmentId }) : null;
            
            var body = $"""
                Dear {d.Customer},

                Thank You! Your payment was received and your appointment is confirmed.

                Receipt No : {paymentId}
                Booking No : {appointmentId}
                Pet        : {d.Pet}
                Service    : {d.Service} ({d.Duration} min)
                Groomer    : {d.Staff}
                Date       : {d.StartTime:dddd, dd MMM yyyy}
                Time       : {d.StartTime:h:mm tt} - {d.EndTime:h:mm tt}
                Amount Paid: RM {d.Price:0.00}

                {(link != null ? "View Or Print Your Receipt (Login Required): " + link : "")}

                To change or cancel a paid booking, please contact us.

                Once Again, Thank You For Choosing PawCare. We look forward to seeing you and your pet soon!
                PawCare Team
                """;

            await mail.SendAsync(d.Email, $"PawCare Booking Confirmed - {appointmentId}", body);
            return true;

        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not send cofirmation email for appointment {Id}", appointmentId);
            return false;
        }
    }

    private async Task<string> NextIdAsync()
    {
        var last = await db.Payments.OrderByDescending(p => p.Id).Select(p => p.Id).FirstOrDefaultAsync();
        var n = last == null ? 0 : int.Parse(last.Substring(1));
        return "Y" + (n + 1).ToString("D6");
    }

    public async Task SyncPaymentAsync(string appointmentId)
    {
        var sessionIds = await db.Payments
            .Where(p => p.AppointmentId == appointmentId && p.Status == PaymentStatus.Pending)
            .Select(p => p.StripeSessionId)
            .ToListAsync();

        logger.LogWarning("SYNC {Appt}: {N} pending checkout session(s)", appointmentId, sessionIds.Count);

        foreach (var sessionId in sessionIds)
        {
            try
            {
                var session = await new SessionService().GetAsync(sessionId);
                logger.LogWarning("SESSION {S}: payment_status={P}, status={St}", sessionId, session.PaymentStatus, session.Status);

                if (session.PaymentStatus == "paid")
                    await MarkPaidAsync(session.Id, session.PaymentIntentId);
            }
            catch (StripeException ex)
            {
                logger.LogWarning(ex, "Could not check Stripe session {S}", sessionId);
            }
        }
    }
}
using Microsoft.AspNetCore.Mvc;
using PawCare.Models;
using PawCare.Services;
using PawCare.ViewModels;
using Stripe;

namespace PawCare.Controllers;

public class CartController(Database db, OrderService orders, ILogger<CartController> logger) : Controller
{
    private const string CartKey = "Cart";

    // GET /Cart  --show the list
    public IActionResult Index()
    {
        var lines = ReadCart();
        var items = new List<CartItemVM>();
        decimal total = 0;

        foreach (var line in lines)
        {
            var product = db.Products.Find(line.Id);
            var service = product == null ? db.ServicePackages.Find(line.Id) : null;

            if (product != null)
            {
                items.Add(new CartItemVM
                {
                    Id = product.Id,
                    Name = product.Name,
                    Type = "Product",
                    Price = product.Price,
                    Qty = line.Qty
                });
                total += product.Price * line.Qty;
            }
            else if (service != null)
            {
                items.Add(new CartItemVM
                {
                    Id = service.Id,
                    Name = service.Name,
                    Type = "Service",
                    Price = service.Price,
                    Qty = 1
                });
                total += service.Price;
            }
            // item deleted from the database: silently skipped
        }

        ViewData["Total"] = total;
        return View(items);
    }

    // POST /Cart/Add
    [HttpPost]
    public IActionResult Add(string id, string? from)
    {
        // server side check: the id must exist in Products or Services
        var product = db.Products.Find(id);
        var service = product == null ? db.ServicePackages.Find(id) : null;

        if (product == null && service == null)
        {
            TempData["Error"] = "That item is not available.";
            return Back(from);
        }

        var lines = ReadCart();
        var line = lines.FirstOrDefault(l => l.Id == id);

        if (line == null)
        {
            lines.Add(new CartLine { Id = id, Qty = 1 });
        }
        else if (product != null)
        {
            // stock check before increasing the quantity
            if (line.Qty + 1 > product.Stock)
            {
                TempData["Error"] = $"{product.Name}: only {product.Stock} left in stock.";
                return Back(from);
            }
            line.Qty += 1;
        }
        else
        {
            TempData["Error"] = $"{service!.Name} is already in your cart.";
            return Back(from);
        }

        SaveCart(lines);
        TempData["Success"] = $"{product?.Name ?? service!.Name} added to cart.";
        return Back(from);
    }

    // POST /Cart/Update
    [HttpPost]
    public IActionResult Update(string id, string op)
    {
        var lines = ReadCart();
        var line = lines.FirstOrDefault(l => l.Id == id);
        if (line == null) return RedirectToAction("Index");

        var product = db.Products.Find(id);

        switch (op)
        {
            case "plus":
                if (product == null)
                {
                    TempData["Error"] = "A service can only be booked once.";
                }
                else if (line.Qty + 1 > product.Stock)
                {
                    TempData["Error"] = $"{product.Name}: only {product.Stock} left in stock.";
                }
                else
                {
                    line.Qty += 1;
                }
                break;

            case "minus":
                line.Qty -= 1;
                if (line.Qty <= 0) lines.Remove(line);
                break;

            case "remove":
                lines.Remove(line);
                break;
        }

        SaveCart(lines);
        return RedirectToAction("Index");
    }

    // POST /Cart/Clear
    [HttpPost]
    public IActionResult Clear()
    {
        HttpContext.Session.Remove(CartKey);
        return RedirectToAction("Index");
    }

    // POST /Cart/Checkout
    // Customers only. Builds a product order and sends the customer to Stripe Checkout.
    [Authorize(Roles = AppRoles.Customer)]
    [HttpPost]
    public async Task<IActionResult> Checkout()
    {
        var customerId = User.CustomerId();
        if (customerId == null) return RedirectToAction("Index");

        var orderLines = new List<(PawCare.Models.Product Product, int Qty)>();
        foreach (var line in ReadCart())
        {
            var product = db.Products.Find(line.Id);
            if (product == null) continue;   // services and removed items are skipped here

            if (line.Qty > product.Stock)
            {
                TempData["Error"] = $"{product.Name}: only {product.Stock} left in stock.";
                return RedirectToAction("Index");
            }
            orderLines.Add((product, line.Qty));
        }

        if (!orderLines.Any())
        {
            TempData["Error"] = "Your cart has no products to check out. Book services from the Services page.";
            return RedirectToAction("Index");
        }

        var order = new Order
        {
            Id = await NextOrderIdAsync(),
            CustomerId = customerId,
            Status = OrderStatus.Pending,
            TotalAmount = orderLines.Sum(l => l.Product.Price * l.Qty),
            Items = orderLines.Select(l => new OrderItem
            {
                ProductId = l.Product.Id,
                Name = l.Product.Name,
                UnitPrice = l.Product.Price,
                Qty = l.Qty
            }).ToList()
        };

        db.Orders.Add(order);
        await db.SaveChangesAsync();

        try
        {
            var returnUrl = Url.Action("Details", "Order", new { id = order.Id }, Request.Scheme)!;
            var email = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
            var url = await orders.CreateCheckoutAsync(order, email, returnUrl);
            HttpContext.Session.Remove(CartKey);
            return Redirect(url);
        }
        catch (StripeException ex)
        {
            order.Status = OrderStatus.Failed;
            await db.SaveChangesAsync();
            logger.LogWarning(ex, "Order {OrderId} checkout failed.", order.Id);
            TempData["Error"] = "Could not start payment. Please try again later.";
            return RedirectToAction("Index");
        }
    }

    private async Task<string> NextOrderIdAsync()
    {
        var last = await db.Orders.OrderByDescending(o => o.Id).Select(o => o.Id).FirstOrDefaultAsync();
        var n = last == null ? 0 : int.Parse(last[1..]);
        return "O" + (n + 1).ToString("D6");
    }

    // ---------- Session helpers ----------

    private List<CartLine> ReadCart()
    {
        var text = HttpContext.Session.GetString(CartKey) ?? "";
        var list = new List<CartLine>();

        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var bits = part.Split(':');
            if (bits.Length != 2) continue;
            if (!int.TryParse(bits[1], out var qty) || qty < 1) continue;
            if (!db.Products.Any(p => p.Id == bits[0]) && !db.ServicePackages.Any(s => s.Id == bits[0]))
                continue;                      // id no longer exists, drop it
            list.Add(new CartLine { Id = bits[0], Qty = qty });
        }
        return list;
    }

    private void SaveCart(List<CartLine> lines)
    {
        var text = string.Join(",", lines.Select(l => $"{l.Id}:{l.Qty}"));
        HttpContext.Session.SetString(CartKey, text);
    }

    // send the user back to the page they clicked from
    private IActionResult Back(string? from) =>
        from == "services"
            ? RedirectToAction("Services", "Home")
            : RedirectToAction("Products", "Home");
}
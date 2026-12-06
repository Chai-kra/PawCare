using PawCare.Extensions;

namespace PawCare.Controllers;


// A very small auto reply helper, no AI service.
// It answers with the data already inside the system.

public class BotController(Database db) : Controller
{
    // GET: Bot/Reply?message
    [HttpGet]
    public IActionResult Reply(string? message)
    {
        // everything is compared in lower case, so the rules below use small letters
        var text = (message ?? "").Trim().ToLowerInvariant();

        if (text.Length == 0 || text.StartsWith("help"))
            return Json(new { reply = "Type a question about our services, prices, opening hours or booking." });

        if (text.StartsWith("hi") || text.StartsWith("hello") || text.StartsWith("hey") || text.Contains("good morning"))
            return Json(new { reply = "Hello! I am the PawCare helper. Ask me about services, product prices, opening hours or how to book." });

        if (text.StartsWith("wl") || text.StartsWith("rc") || text.StartsWith("kl"))
            return Json(new { reply = "This is our shop worker, u can meet them at the store." });

        if (text.ContainsAny("hour", "open", "close", "opening", "weekend"))
            return Json(new { reply = "We are open Monday to Saturday, 9:00 am to 7:00 pm. Closed on Sunday." });

        if (text.ContainsAny("book", "appointment", "slot", "reserve", "schedule"))
            return Json(new { reply = "To book: log in, open the Services page, click Book on a package, then choose a date and time. Your bookings appear under My Appointments." });

        if (text.ContainsAny("cart", "checkout", "order"))
            return Json(new { reply = "Your cart can hold services and products at the same time. Click the Cart button at the top right to review it, then Checkout." });

        if (text.ContainsAny("contact", "phone", "email", "address", "where are you", "location"))
            return Json(new { reply = "You can reach us at +60 3-1234 5678 or hello@pawcare.com. The full address is on the Contact page." });

        var products = db.Products.AsNoTracking().ToList();
        var services = db.ServicePackages.AsNoTracking().ToList();

        // ask for one item first, so how much is the comb is not answer by the price list
        var productHit = products.FirstOrDefault(p => Matches(text, p.Name));
        if (productHit != null)
            return Json(new
            {
                reply = $"{productHit.Name} costs RM {productHit.Price:0.00} and we have {productHit.Stock} in stock. You can add it to your cart on the Products page."
            });

        var serviceHit = services.FirstOrDefault(s => Matches(text, s.Name));
        if (serviceHit != null)
            return Json(new
            {
                reply = $"{serviceHit.Name} is RM {serviceHit.Price:0.00} and takes about {serviceHit.Duration} minutes. Click Book on the Services page to pick a date."
            });

        if (text.ContainsAny("price", "cost", "how much"))
            return Json(new
            {
                reply = "Products: " + string.Join(", ", products.Select(p => $"{p.Name} RM {p.Price:0.00}"))
                      + ". Services: " + string.Join(", ", services.Select(s => $"{s.Name} RM {s.Price:0.00}")) + "."
            });

        if (text.ContainsAny("service", "package", "groom", "bath"))
            return Json(new
            {
                reply = "Our packages: " + string.Join(", ", services.Select(s => $"{s.Name} ({s.Duration} min, RM {s.Price:0.00})")) + "."
            });

        if (text.ContainsAny("product", "shop", "buy", "stock"))
            return Json(new
            {
                reply = "We sell " + string.Join(", ", products.Select(p => $"{p.Name} (RM {p.Price:0.00})")) + "."
            });

        return Json(new { reply = "Sorry, I did not get that. Try asking about prices, opening hours, services or booking." });
    }

    // A product or service name counts as a hit when the message contains one of its longer words, exp "comb" for "Metal comb".
    private static bool Matches(string text, string name)
    {
        return name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                   .Any(w => w.Length >= 4 && text.Contains(w.ToLowerInvariant()));
    }
}

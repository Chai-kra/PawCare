using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawCare.Models;
using PawCare.Services;

namespace PawCare.Controllers;

[Authorize(Roles = AppRoles.Customer)]
public class OrderController(Database db, OrderService orders) : Controller
{
    // GET /Order/Details/{id} -- order receipt after checkout
    public async Task<IActionResult> Details(string id)
    {
        var order = await db.Orders.Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id && o.CustomerId == User.CustomerId());
        if (order == null) return NotFound();

        // Confirm the payment right away when the customer returns;
        // the webhook still covers orders the customer never comes back to.
        await orders.ReconcileAsync(order);

        return View(order);
    }
}

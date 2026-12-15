namespace PawCare.Controllers;

[Authorize(Roles = AppRoles.StaffOrAdmin)]
public class ManageController(Database db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var holdCutoff = DateTime.Now.AddMinutes(-BookingRules.HoldMinutes);
        var now = DateTime.Now;

        var serviceRevenue = await db.Payments
            .Where(p => p.Status == PaymentStatus.Paid && p.PaidAt >= monthStart)
            .SumAsync(p => (decimal?)p.Amount) ?? 0m;
        var productRevenue = await db.Orders
            .Where(o => o.Status == OrderStatus.Paid && o.PaidAt >= monthStart)
            .SumAsync(o => (decimal?)o.TotalAmount) ?? 0m;

        var customers = await db.Customers.CountAsync();
        var pets = await db.Pets.CountAsync();
        var staff = await db.Staff.CountAsync();

        var pendingPayments = await db.Appointments.CountAsync(a =>
            a.Status == AppointmentStatus.PendingPayment && a.CreatedAt >= holdCutoff);

        // Paid = appointment payments + product orders that are paid
        var paidAppointments = await db.Payments.CountAsync(p => p.Status == PaymentStatus.Paid);
        var paidOrders = await db.Orders.CountAsync(o => o.Status == OrderStatus.Paid);
        var totalPaid = paidAppointments + paidOrders;

        ViewBag.PaymentChart = new[]
        {
            new { label = "Awaiting payment", value = pendingPayments },
            new { label = "Total paid", value = totalPaid }
        };
        ViewBag.PeopleChart = new[]
        {
            new { label = "Customers", value = customers },
            new { label = "Staff", value = staff },
            new { label = "Pets", value = pets }
        };

        var vm = new DashboardVM
        {
            Customers = customers,
            Pets = pets,
            Staff = staff,
            Products = await db.Products.CountAsync(),
            TodayAppointments = await db.Appointments.CountAsync(a =>
                a.StartTime >= today && a.StartTime < tomorrow
                && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.Expired),
            PendingPayments = pendingPayments,
            RevenueThisMonth = serviceRevenue + productRevenue,
            ServiceRevenueThisMonth = serviceRevenue,
            ProductRevenueThisMonth = productRevenue,
            Next = await db.Appointments
                .Where(a => a.StartTime >= now
                    && (a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.PendingPayment))
                .OrderBy(a => a.StartTime)
                .Take(8)
                .Select(a => new AppointmentRowVM
                {
                    Id = a.Id,
                    StartTime = a.StartTime,
                    CustomerName = a.Customers.Name,
                    PetName = a.Pets.Name,
                    StaffName = a.Staffs.Name,
                    Service = a.ServicePackages.Name,
                    Price = a.Price,
                    Status = a.Status
                })
                .ToListAsync()
        };
        return View(vm);
    }
}
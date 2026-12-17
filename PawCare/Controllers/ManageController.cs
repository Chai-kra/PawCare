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

        // Pie chart: appointment counts by status from the database
        var statusOrder = new[]
        {
            AppointmentStatus.PendingPayment,
            AppointmentStatus.Confirmed,
            AppointmentStatus.Completed,
            AppointmentStatus.Cancelled,
            AppointmentStatus.NoShow,
            AppointmentStatus.Expired
        };
        var statusCounts = await db.Appointments
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();
        ViewBag.AppointmentStatusChart = statusOrder
            .Select(s => new
            {
                label = s switch
                {
                    AppointmentStatus.PendingPayment => "Pending payment",
                    AppointmentStatus.Confirmed => "Confirmed",
                    AppointmentStatus.Completed => "Completed",
                    AppointmentStatus.Cancelled => "Cancelled",
                    AppointmentStatus.NoShow => "No-show",
                    AppointmentStatus.Expired => "Expired",
                    _ => s.ToString()
                },
                value = statusCounts.FirstOrDefault(x => x.Status == s)?.Count ?? 0
            })
            .Where(x => x.value > 0) // only show statuses that have records
            .ToArray();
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
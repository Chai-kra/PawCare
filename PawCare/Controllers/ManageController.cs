namespace PawCare.Controllers;

//I dont know how to combine the 4 management controllers into one but still have seperate pages 
//So 4 controllers it is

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

        var vm = new DashboardVM
        {
            Customers = await db.Customers.CountAsync(),
            Pets = await db.Pets.CountAsync(),
            Staff = await db.Staff.CountAsync(),
            Products = await db.Products.CountAsync(),
            TodayAppointments = await db.Appointments.CountAsync(a =>
                a.StartTime >= today && a.StartTime < tomorrow
                && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.Expired),
            PendingPayments = await db.Appointments.CountAsync(a =>
                a.Status == AppointmentStatus.PendingPayment && a.CreatedAt >= holdCutoff),
            RevenueThisMonth = serviceRevenue + productRevenue,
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
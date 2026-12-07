using Microsoft.AspNetCore.Mvc.Rendering;
using PawCare.Services;

namespace PawCare.Controllers;

[Authorize(Roles = AppRoles.StaffOrAdmin)]
public class ManageAppointmentsController(Database db, PaymentService payments) : Controller
{
    public async Task<IActionResult> Index(string? q, AppointmentStatus? status, DateTime? from, DateTime? to, string? customerId)
    {
        q = q?.Trim();
        var query = db.Appointments.AsQueryable();
        if (!string.IsNullOrEmpty(q))
            query = query.Where(a => a.Id == q || a.Customers.Name.Contains(q)
                                  || a.Pets.Name.Contains(q) || a.Staffs.Name.Contains(q));
        if (status.HasValue) query = query.Where(a => a.Status == status.Value);
        if (from.HasValue) query = query.Where(a => a.StartTime >= from.Value.Date);
        if (to.HasValue) query = query.Where(a => a.StartTime < to.Value.Date.AddDays(1));
        if (!string.IsNullOrEmpty(customerId)) query = query.Where(a => a.CustomerId == customerId);

        var rows = await query.OrderByDescending(a => a.StartTime).Take(300)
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
            }).ToListAsync();

        ViewData["Q"] = q;
        ViewData["Status"] = status;
        ViewData["From"] = from?.ToString("yyyy-MM-dd");
        ViewData["To"] = to?.ToString("yyyy-MM-dd");
        ViewData["CustomerId"] = customerId;
        return View(rows);
    }

    public async Task<IActionResult> Details(string id)
    {
        var vm = await db.Appointments.Where(a => a.Id == id).Select(a => new ManageAppointmentDetailVM
        {
            Id = a.Id,
            CustomerId = a.CustomerId,
            CustomerName = a.Customers.Name,
            CustomerEmail = a.Customers.Email,
            CustomerPhone = a.Customers.Phone,
            PetName = a.Pets.Name,
            StaffName = a.Staffs.Name,
            Service = a.ServicePackages.Name,
            Duration = a.ServicePackages.Duration,
            Price = a.Price,
            StartTime = a.StartTime,
            EndTime = a.EndTime,
            Status = a.Status,
            Notes = a.Notes,
            CancelReason = a.CancelReason,
            CancelledAt = a.CancelledAt,
            CreatedAt = a.CreatedAt,
            PaymentStatus = db.Payments.Where(p => p.AppointmentId == a.Id)
                .OrderByDescending(p => p.CreatedAt)
                .Select(p => (PaymentStatus?)p.Status).FirstOrDefault()
        }).FirstOrDefaultAsync();

        return vm == null ? NotFound() : View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var vm = new AppointmentFormVM { StartTime = DateTime.Today.AddDays(1).AddHours(9) };
        await FillListsAsync(vm);
        return View("Form", vm);
    }

    [HttpPost]
    public async Task<IActionResult> Create(AppointmentFormVM vm)
    {
        ServicePackage? pkg = null;
        if (ModelState.IsValid)
        {
            pkg = await db.ServicePackages.FindAsync(vm.ServicePackageId);
            if (pkg == null) ModelState.AddModelError(nameof(vm.ServicePackageId), "That service no longer exists.");
            if (!await db.Pets.AnyAsync(p => p.Id == vm.PetId))
                ModelState.AddModelError(nameof(vm.PetId), "That pet no longer exists.");
            if (!await db.Staff.AnyAsync(s => s.Id == vm.StaffId))
                ModelState.AddModelError(nameof(vm.StaffId), "That staff member no longer exists.");
        }
        if (ModelState.IsValid && vm.Status is AppointmentStatus.PendingPayment or AppointmentStatus.Confirmed)
        {
            var start = vm.StartTime!.Value;
            var problem = await CheckSlotAsync(start, start.AddMinutes(pkg!.Duration), vm.StaffId!, vm.PetId!, null);
            if (problem != null) ModelState.AddModelError(nameof(vm.StartTime), problem);
        }
        if (!ModelState.IsValid)
        {
            await FillListsAsync(vm);
            return View("Form", vm);
        }

        var petOwner = await db.Pets.Where(p => p.Id == vm.PetId).Select(p => p.CustomerId).FirstAsync();
        string? last = await db.Appointments.MaxAsync(x => x.Id);
        var begin = vm.StartTime!.Value;
        var appt = new Appointment
        {
            Id = Ids.Next(last, 'A'),
            CustomerId = petOwner,
            PetId = vm.PetId!,
            StaffId = vm.StaffId!,
            ServicePackageId = pkg!.Id,
            StartTime = begin,
            EndTime = begin.AddMinutes(pkg.Duration),
            Price = pkg.Price,
            Status = vm.Status,
            Notes = string.IsNullOrWhiteSpace(vm.Notes) ? null : vm.Notes.Trim(),
            CreatedAt = DateTime.Now
        };
        if (appt.Status == AppointmentStatus.Cancelled)
        {
            appt.CancelledAt = DateTime.Now;
            appt.CancelReason = string.IsNullOrWhiteSpace(vm.CancelReason) ? "Cancelled by staff" : vm.CancelReason.Trim();
        }
        db.Appointments.Add(appt);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Appointment {appt.Id} created.";
        return RedirectToAction(nameof(Details), new { id = appt.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var appt = await LoadAsync(id);
        if (appt == null) return NotFound();
        var vm = new AppointmentFormVM
        {
            Id = appt.Id,
            PetId = appt.PetId,
            ServicePackageId = appt.ServicePackageId,
            StaffId = appt.StaffId,
            StartTime = appt.StartTime,
            Status = appt.Status,
            Notes = appt.Notes,
            CancelReason = appt.CancelReason
        };
        SetLabels(vm, appt);
        await FillListsAsync(vm);
        return View("Form", vm);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(AppointmentFormVM vm)
    {
        var appt = await LoadAsync(vm.Id);
        if (appt == null) return NotFound();

        // pet and package are fixed once booked
        vm.PetId = appt.PetId;
        vm.ServicePackageId = appt.ServicePackageId;
        ModelState.Remove(nameof(vm.PetId));
        ModelState.Remove(nameof(vm.ServicePackageId));

        var closed = appt.Status is AppointmentStatus.Cancelled or AppointmentStatus.Expired;
        if (closed && vm.Status != appt.Status)
            ModelState.AddModelError(nameof(vm.Status), "A cancelled or expired appointment cannot be reopened. Create a new one instead.");

        if (ModelState.IsValid && !await db.Staff.AnyAsync(s => s.Id == vm.StaffId))
            ModelState.AddModelError(nameof(vm.StaffId), "That staff member no longer exists.");

        var start = vm.StartTime ?? appt.StartTime;
        var end = start.AddMinutes(appt.ServicePackages.Duration);
        if (ModelState.IsValid && vm.Status is AppointmentStatus.PendingPayment or AppointmentStatus.Confirmed)
        {
            var problem = await CheckSlotAsync(start, end, vm.StaffId!, appt.PetId, appt.Id);
            if (problem != null) ModelState.AddModelError(nameof(vm.StartTime), problem);
        }
        if (!ModelState.IsValid)
        {
            SetLabels(vm, appt);
            await FillListsAsync(vm);
            return View("Form", vm);
        }

        var cancelling = appt.Status != AppointmentStatus.Cancelled && vm.Status == AppointmentStatus.Cancelled;
        appt.StartTime = start;
        appt.EndTime = end;
        appt.StaffId = vm.StaffId!;
        appt.Notes = string.IsNullOrWhiteSpace(vm.Notes) ? null : vm.Notes.Trim();
        appt.Status = vm.Status;
        if (cancelling)
        {
            appt.CancelledAt = DateTime.Now;
            appt.CancelReason = string.IsNullOrWhiteSpace(vm.CancelReason) ? "Cancelled by staff" : vm.CancelReason.Trim();
        }
        await db.SaveChangesAsync();

        if (cancelling)
        {
            try { await payments.HandleCancellationAsync(appt.Id); }   // refunds a paid booking / expires the checkout
            catch (Exception)
            {
                TempData["Error"] = "Appointment cancelled, but the refund could not be processed automatically. Please check Stripe.";
                return RedirectToAction(nameof(Details), new { id = appt.Id });
            }
        }
        TempData["Success"] = "Appointment updated.";
        return RedirectToAction(nameof(Details), new { id = appt.Id });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string id)
    {
        var appt = await db.Appointments.FindAsync(id);
        if (appt == null) return NotFound();

        if (await db.Payments.AnyAsync(p => p.AppointmentId == id))
        {
            TempData["Error"] = "This appointment has payment records and cannot be deleted. Cancel it instead.";
            return RedirectToAction(nameof(Details), new { id });
        }
        db.Appointments.Remove(appt);
        await db.SaveChangesAsync();
        TempData["Success"] = "Appointment deleted.";
        return RedirectToAction(nameof(Index));
    }

    // ------------------------------------------------------------ helpers
    private Task<Appointment?> LoadAsync(string? id) =>
        db.Appointments.Include(a => a.Pets).Include(a => a.Customers).Include(a => a.ServicePackages)
            .FirstOrDefaultAsync(a => a.Id == id);

    private static void SetLabels(AppointmentFormVM vm, Appointment a)
    {
        vm.PetLabel = $"{a.Pets.Name} ({a.Pets.Type}) - {a.Customers.Name}";
        vm.PackageLabel = $"{a.ServicePackages.Name} - RM {a.Price:0.00}, {a.ServicePackages.Duration} min";
    }

    private async Task FillListsAsync(AppointmentFormVM vm)
    {
        vm.Pets = await db.Pets.OrderBy(p => p.Name)
            .Select(p => new SelectListItem { Text = p.Name + " (" + p.Type + ") - " + p.Customer.Name, Value = p.Id })
            .ToListAsync();
        vm.Staff = await db.Staff.OrderBy(s => s.Name)
            .Select(s => new SelectListItem { Text = s.Name + " (" + s.Role + ")", Value = s.Id })
            .ToListAsync();
        var pkgs = await db.ServicePackages.OrderBy(p => p.Id).ToListAsync();
        vm.Packages = pkgs.Select(p => new SelectListItem
        {
            Text = $"{p.Name} - RM {p.Price:0.00}, {p.Duration} min",
            Value = p.Id
        }).ToList();
    }

    // Returns an error message, or null when the slot is fine.
    private async Task<string?> CheckSlotAsync(DateTime start, DateTime end, string staffId, string petId, string? exceptId)
    {
        if (!BookingRules.IsOpen(start) || start < BookingRules.OpenTime(start) || end > BookingRules.CloseTime(start))
            return "That time is outside opening hours (Mon-Fri 9:00-18:00, Sat 9:00-16:00, closed Sunday).";

        var holdCutoff = DateTime.Now.AddMinutes(-BookingRules.HoldMinutes);
        var clashes = db.Appointments.Where(a => a.Id != exceptId
            && a.StartTime < end && a.EndTime > start
            && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.Expired
            && !(a.Status == AppointmentStatus.PendingPayment && a.CreatedAt < holdCutoff));

        if (await clashes.AnyAsync(a => a.StaffId == staffId))
            return "That staff member already has an appointment overlapping this time.";
        if (await clashes.AnyAsync(a => a.PetId == petId))
            return "This pet already has an appointment overlapping this time.";
        return null;
    }
}
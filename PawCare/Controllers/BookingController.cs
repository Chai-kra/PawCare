using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using PawCare.Models;
using PawCare.Services;
using System.Security.Claims;

namespace PawCare.Controllers;

[Authorize(Roles = "Customer")]
public class BookingController(Database db, PaymentService payments) : Controller
{
    private string? CustomerId => User.CustomerId();

    private IQueryable<Appointment> MyAppointments => db.Appointments.Where(a => a.CustomerId == CustomerId);

    private IQueryable<Payment> MyPaidPayment(string appointmentId) =>
        db.Payments.Where(p => p.AppointmentId == appointmentId
                            && p.Status == PaymentStatus.Paid
                            && p.Appointments.CustomerId == CustomerId);

    // Only one booking is checked and saved at a time (see TryBookAsync)
    private static readonly SemaphoreSlim bookingLock = new(1, 1);

    // ------------------------------------------------------------ My appointments
    public async Task<IActionResult> Menu(AppointmentListPageVM vm)
    {
        await ExpireOldHoldAsync();

        var all = await MyAppointments
            .Select(a => new AppointmentListVM
            {
                Id = a.Id,
                StartTime = a.StartTime,
                PetName = a.Pets.Name,
                StaffName = a.Staffs.Name,
                Name = a.ServicePackages.Name,
                Price = a.Price,
                Status = a.Status
            })
            .ToListAsync();

        foreach (var a in all)
            a.CanCancel = BookingRules.CanCancel(a.Status, a.StartTime);

        var q = vm.Q?.Trim();
        bool Has(string text) => text.Contains(q!, StringComparison.OrdinalIgnoreCase);

        vm.Matches = all.Where(a =>
            (string.IsNullOrEmpty(q) || Has(a.Id) || Has(a.PetName) || Has(a.Name) || Has(a.StaffName)) &&
            (vm.Status == null || a.Status == vm.Status) &&
            (string.IsNullOrEmpty(vm.Pet) || a.PetName == vm.Pet) &&
            (vm.FromDate == null || a.StartTime.Date >= vm.FromDate.Value.Date) &&
            (vm.ToDate == null || a.StartTime.Date <= vm.ToDate.Value.Date)).ToList();

        vm.Pets = new SelectList(all.Select(a => a.PetName).Distinct().OrderBy(n => n));
        return View(vm);
    }

    // ------------------------------------------------------------ Calendar data (FullCalendar calls this)
    [HttpGet]
    public async Task<IActionResult> Events()
    {
        var rows = await MyAppointments
            .Where(a => a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.Expired)
            .Select(a => new
            {
                a.Id,
                a.StartTime,
                a.EndTime,
                a.Status,
                Pet = a.Pets.Name,
                Service = a.ServicePackages.Name
            })
            .ToListAsync();

        return Json(rows.Select(a => new
        {
            id = a.Id,
            title = $"{a.Pet} · {a.Service}",
            start = a.StartTime.ToString("yyyy-MM-ddTHH:mm:ss"),
            end = a.EndTime.ToString("yyyy-MM-ddTHH:mm:ss"),
            url = Url.Action(nameof(Details), "Booking", new { id = a.Id }),
            classNames = new[] { "fc-" + a.Status.ToString().ToLower() }
        }));
    }

    // ------------------------------------------------------------ Create
    [HttpGet]
    public async Task<IActionResult> Create(string? packageId)
    {
        // A booking needs a pet. If there is none yet, add one first and come straight back here.
        if (!await db.Pets.AnyAsync(p => p.CustomerId == CustomerId))
        {
            TempData["Error"] = "Please add a pet before booking an appointment.";
            var back = Url.Action("Create", "Booking", new { packageId });
            return RedirectToAction("Create", "Pet", new { returnUrl = back });
        }

        var vm = new BookingVM();

        // Coming from the Services page: preselect the service that was clicked.
        if (!string.IsNullOrEmpty(packageId) && await db.ServicePackages.AnyAsync(p => p.Id == packageId))
            vm.ServicePackageId = packageId;

        await FillListsAsync(vm);
        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> Create(BookingVM vm)
    {
        if (ModelState.IsValid)
        {
            var package = await db.ServicePackages.FindAsync(vm.ServicePackageId);
            // The pet must belong to the signed-in customer (a posted id proves nothing)
            var pet = await db.Pets.FirstOrDefaultAsync(p => p.Id == vm.PetId && p.CustomerId == CustomerId);

            var holdCutoff = DateTime.Now.AddMinutes(-BookingRules.HoldMinutes);
            var openHolds = await MyAppointments.CountAsync(a =>
                a.Status == AppointmentStatus.PendingPayment && a.CreatedAt >= holdCutoff);

            if (package == null) ModelState.AddModelError("ServicePackageId", "That service package is no longer available.");
            if (pet == null) ModelState.AddModelError("PetId", "Please choose one of your own pets.");
            if (openHolds >= BookingRules.MaxOpenHolds)
                ModelState.AddModelError("", $"You already have {openHolds} unpaid bookings. Please pay or cancel one first, or wait {BookingRules.HoldMinutes} minutes for it to expire.");

            if (ModelState.IsValid)
            {
                var appt = await TryBookAsync(vm, package!, pet!);
                if (appt != null)
                {
                    TempData["Success"] = $"Appointment {appt.Id} created. Please complete payment within {BookingRules.HoldMinutes} minutes to confirm it.";
                    return RedirectToAction(nameof(Details), new { id = appt.Id });
                }
                ModelState.AddModelError("SlotTime", "Sorry, that time slot is no longer available. Please choose another.");
            }
        }

        await FillListsAsync(vm);
        return View(vm);
    }

    // Re-checks the time and saves the booking, one customer at a time,
    // so two people cannot be given the same groomer for the same slot.
    private async Task<Appointment?> TryBookAsync(BookingVM vm, ServicePackage package, Pet pet)
    {
        var start = vm.Date!.Value.Date + TimeSpan.Parse(vm.SlotTime!);
        if (!BookingRules.IsBookableTime(start, package.Duration)) return null;

        await bookingLock.WaitAsync();
        try
        {
            var freeStaff = await GetFreeStaffAsync(start, package.Duration, vm.StaffId, pet.Id);
            if (freeStaff.Count == 0) return null;

            var appt = new Appointment
            {
                Id = await NextAppointmentIdAsync(),
                CustomerId = CustomerId,
                PetId = pet.Id,
                StaffId = freeStaff[0],
                ServicePackageId = package.Id,
                StartTime = start,
                EndTime = start.AddMinutes(package.Duration),
                Price = package.Price,
                Notes = string.IsNullOrWhiteSpace(vm.Notes) ? null : vm.Notes.Trim(),
                Status = AppointmentStatus.PendingPayment,
                CreatedAt = DateTime.Now
            };
            db.Appointments.Add(appt);
            await db.SaveChangesAsync();
            return appt;
        }
        finally
        {
            bookingLock.Release();
        }
    }

    // ------------------------------------------------------------ AJAX: list the free time
    [HttpGet]
    public async Task<IActionResult> Slots(DateTime date, string servicePackageId, string? staffId, string? petId)
    {
        var minutes = await db.ServicePackages
            .Where(p => p.Id == servicePackageId)
            .Select(p => p.Duration)
            .FirstOrDefaultAsync();

        // Only a pet that belongs to this customer counts for the "pet cannot be in two places" check
        petId = await db.Pets
            .Where(p => p.Id == petId && p.CustomerId == CustomerId)
            .Select(p => p.Id)
            .FirstOrDefaultAsync();

        var times = new List<DateTime>();
        if (minutes > 0)
        {
            for (var t = BookingRules.OpenTime(date); t < BookingRules.CloseTime(date); t = t.AddMinutes(BookingRules.SlotStepMinutes))
            {
                if (BookingRules.IsBookableTime(t, minutes) && (await GetFreeStaffAsync(t, minutes, staffId, petId)).Count > 0)
                    times.Add(t);
            }
        }

        return PartialView("_Slots", times);
    }

    // ------------------------------------------------------------ Details
    public async Task<IActionResult> Details(string id, bool paid = false)
    {
        await ExpireOldHoldAsync();

        var vm = await MyAppointments
            .Where(a => a.Id == id)
            .Select(a => new AppointmentDetailVM
            {
                Id = a.Id,
                StartTime = a.StartTime,
                EndTime = a.EndTime,
                PetName = a.Pets.Name,
                StaffName = a.Staffs.Name,
                Name = a.ServicePackages.Name,
                Duration = a.ServicePackages.Duration,
                Price = a.Price,
                Status = a.Status,
                Notes = a.Notes,
                CancelReason = a.CancelReason
            })
            .FirstOrDefaultAsync();
        if (vm == null) return NotFound();

        vm.CanCancel = BookingRules.CanCancel(vm.Status, vm.StartTime);
        ViewBag.JustPaid = paid;
        return View(vm);
    }

    // ------------------------------------------------------------ Receipt
    public async Task<IActionResult> Receipt(string id)
    {
        var vm = await MyPaidPayment(id)
            .Select(p => new ReceiptVM
            {
                ReceiptNo = p.Id,
                AppointmentId = p.AppointmentId,
                CustomerName = p.Appointments.Customers.Name,
                CustomerEmail = p.Appointments.Customers.Email,
                PetName = p.Appointments.Pets.Name,
                StaffName = p.Appointments.Staffs.Name,
                Name = p.Appointments.ServicePackages.Name,
                Duration = p.Appointments.ServicePackages.Duration,
                StartTime = p.Appointments.StartTime,
                EndTime = p.Appointments.EndTime,
                Amount = p.Amount,
                PaidAt = p.PaidAt ?? p.CreatedAt
            })
            .FirstOrDefaultAsync();

        return vm == null ? NotFound() : View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> EmailReceipt(string id)
    {
        var paymentId = await MyPaidPayment(id).Select(p => p.Id).FirstOrDefaultAsync();
        if (paymentId == null) return NotFound();

        var ok = await payments.SendReceiptEmailAsync(paymentId, id);
        if (ok) TempData["Success"] = "Receipt sent to your email.";
        else TempData["Error"] = "Sorry, we could not send the email. Please try again later.";

        return RedirectToAction(nameof(Receipt), new { id });
    }

    // ------------------------------------------------------------ Cancel (with reason)
    [HttpGet]
    public async Task<IActionResult> Cancel(string id)
    {
        var a = await FindMyAppointmentWithPetAsync(id);
        if (a == null) return NotFound();

        if (!BookingRules.CanCancel(a.Status, a.StartTime))
        {
            TempData["Error"] = $"This appointment can no longer be cancelled online (it must be at least {BookingRules.MinCancelHours} hours away).";
            return RedirectToAction(nameof(Details), new { id });
        }

        return View(new CancelVM { Id = a.Id, PetName = a.Pets.Name, StartTime = a.StartTime });
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(CancelVM vm)
    {
        var a = await FindMyAppointmentWithPetAsync(vm.Id);
        if (a == null) return NotFound();

        if (!BookingRules.CanCancel(a.Status, a.StartTime))
            ModelState.AddModelError("", "This appointment can no longer be cancelled.");

        if (ModelState.IsValid)
        {
            a.Status = AppointmentStatus.Cancelled;
            a.CancelReason = vm.Reason.Trim();
            a.CancelledAt = DateTime.Now;
            await db.SaveChangesAsync();
            await payments.HandleCancellationAsync(a.Id);

            TempData["Success"] = "Your appointment has been cancelled.";
            return RedirectToAction(nameof(Menu));
        }

        vm.PetName = a.Pets.Name;
        vm.StartTime = a.StartTime;
        return View(vm);
    }

    // ------------------------------------------------------------ Pay (Stripe Checkout)
    [HttpPost]
    public async Task<IActionResult> Pay(string id)
    {
        var a = await MyAppointments.Include(x => x.ServicePackages).FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return NotFound();

        if (a.Status != AppointmentStatus.PendingPayment)
            return RedirectToAction(nameof(Details), new { id });

        if (a.CreatedAt < DateTime.Now.AddMinutes(-BookingRules.HoldMinutes))
        {
            TempData["Error"] = $"Your {BookingRules.HoldMinutes}-minute hold has expired. Please book again.";
            return RedirectToAction(nameof(Menu));
        }

        var returnUrl = Url.Action(nameof(Details), "Booking", new { id }, Request.Scheme)!;
        var url = await payments.CreateCheckoutAsync(a, a.ServicePackages.Name,
            User.FindFirst(ClaimTypes.Email)?.Value, returnUrl);
        return Redirect(url);
    }

    // ------------------------------------------------------------ helpers
    private Task<Appointment?> FindMyAppointmentWithPetAsync(string id) =>
        MyAppointments.Include(x => x.Pets).FirstOrDefaultAsync(x => x.Id == id);

    private async Task<string> NextAppointmentIdAsync()
    {
        var last = await db.Appointments.OrderByDescending(a => a.Id).Select(a => a.Id).FirstOrDefaultAsync();
        var n = last == null ? 0 : int.Parse(last.Substring(1));
        return "A" + (n + 1).ToString("D6");
    }

    private async Task FillListsAsync(BookingVM vm)
    {
        // Only this customer's own pets, e.g. "Mochi (Dog)"
        vm.Pets = await db.Pets
            .Where(p => p.CustomerId == CustomerId)
            .OrderBy(p => p.Name)
            .Select(p => new SelectListItem { Text = p.Name + " (" + p.Type + ")", Value = p.Id })
            .ToListAsync();

        // Only staff with Role "Staff" can handle a pet (admins cannot)
        vm.Staff = await db.Staff.Where(s => s.Role == "Staff").OrderBy(s => s.Name)
            .Select(s => new SelectListItem { Text = s.Name, Value = s.Id })
            .ToListAsync();

        vm.Packages = await db.ServicePackages.OrderBy(p => p.Id)
            .Select(p => new PackageOptionVM { Id = p.Id, Name = p.Name, Price = p.Price, Duration = p.Duration })
            .ToListAsync();
    }

    // Unpaid bookings older than the hold time become Expired
    private async Task ExpireOldHoldAsync()
    {
        var cutoff = DateTime.Now.AddMinutes(-BookingRules.HoldMinutes);
        await MyAppointments
            .Where(a => a.Status == AppointmentStatus.PendingPayment && a.CreatedAt < cutoff)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AppointmentStatus.Expired));
    }

    // Which staff are free from 'start' for 'minutes'? Returns their Ids (empty list = the time is not available)
    private async Task<List<string>> GetFreeStaffAsync(DateTime start, int minutes, string? staffId, string? petId)
    {
        var end = start.AddMinutes(minutes);
        var holdCutoff = DateTime.Now.AddMinutes(-BookingRules.HoldMinutes);

        // Appointments that overlap this time. Cancelled and expired ones, and unpaid ones older than the hold time, do not count.
        var clashes = await db.Appointments
            .Where(a => a.StartTime < end && a.EndTime > start
                     && a.Status != AppointmentStatus.Cancelled
                     && a.Status != AppointmentStatus.Expired
                     && !(a.Status == AppointmentStatus.PendingPayment && a.CreatedAt < holdCutoff))
            .ToListAsync();

        // The pet cannot be in two places at once
        if (!string.IsNullOrEmpty(petId) && clashes.Any(a => a.PetId == petId))
            return [];

        // Staff who can handle pets and are not busy (or just the one the customer picked)
        var busyStaff = clashes.Select(a => a.StaffId).ToList();
        var staff = db.Staff.Where(s => s.Role == "Staff" && !busyStaff.Contains(s.Id));
        if (!string.IsNullOrEmpty(staffId))
            staff = staff.Where(s => s.Id == staffId);

        return await staff.Select(s => s.Id).ToListAsync();
    }
}
using Microsoft.AspNetCore.Mvc.Rendering;
using PawCare.Extensions;
namespace PawCare.Controllers;

[Authorize(Roles = AppRoles.StaffOrAdmin)]
public class ManageCustomersController(Database db, Helper hp) : Controller
{
    private const string PhotoFolder = "photos";
    private const string PetFolder = "pets";
    public async Task<IActionResult> Index(string? q, string? sort, string? dir)
    {
        q = q?.Trim();
        (sort, dir) = NormalizeSort(sort, dir, "name");

        var query = db.Customers.AsQueryable();
        if (!string.IsNullOrEmpty(q))
            query = query.Where(c => c.Name.Contains(q) || c.Email.Contains(q)
                                  || c.Id == q || (c.Phone != null && c.Phone.Contains(q)));

        var projected = query.Select(c => new CustomerRowVM
        {
            Id = c.Id,
            Name = c.Name,
            Email = c.Email,
            Phone = c.Phone,
            EmailConfirmed = c.EmailConfirmed,
            PetCount = c.Pets.Count,
            AppointmentCount = db.Appointments.Count(a => a.CustomerId == c.Id)
        });

        projected = (sort, dir == "desc") switch
        {
            ("id", false) => projected.OrderBy(c => c.Id),
            ("id", true) => projected.OrderByDescending(c => c.Id),
            ("email", false) => projected.OrderBy(c => c.Email),
            ("email", true) => projected.OrderByDescending(c => c.Email),
            ("phone", false) => projected.OrderBy(c => c.Phone),
            ("phone", true) => projected.OrderByDescending(c => c.Phone),
            ("verified", false) => projected.OrderBy(c => c.EmailConfirmed).ThenBy(c => c.Name),
            ("verified", true) => projected.OrderByDescending(c => c.EmailConfirmed).ThenBy(c => c.Name),
            ("pets", false) => projected.OrderBy(c => c.PetCount).ThenBy(c => c.Name),
            ("pets", true) => projected.OrderByDescending(c => c.PetCount).ThenBy(c => c.Name),
            ("appointments", false) => projected.OrderBy(c => c.AppointmentCount).ThenBy(c => c.Name),
            ("appointments", true) => projected.OrderByDescending(c => c.AppointmentCount).ThenBy(c => c.Name),
            ("name", true) => projected.OrderByDescending(c => c.Name),
            _ => projected.OrderBy(c => c.Name),
        };

        ViewData["Q"] = q;
        ViewData["Sort"] = sort;
        ViewData["Dir"] = dir;
        var rows = await projected.ToListAsync();
        if (Request.IsAjax())
            return PartialView("_CustomerList", rows);
        return View(rows);
    }
    [HttpGet]
    public IActionResult Create() => View("Form", new CustomerFormVM());
    [HttpPost]
    public async Task<IActionResult> Create(CustomerFormVM vm)
    {
        var email = vm.Email.Trim().ToLower();
        var pwError = PasswordCheck.Validate(vm.Password, required: true);
        if (pwError != null) ModelState.AddModelError(nameof(vm.Password), pwError);
        if (!hp.TryNormalizePhone(vm.Phone, out var phone))
            ModelState.AddModelError(nameof(vm.Phone), "Enter a valid phone number, e.g. +60 12-345 6789.");
        if (ModelState.IsValid && await EmailTakenAsync(email, null))
            ModelState.AddModelError(nameof(vm.Email), "That email is already registered.");
        if (!ModelState.IsValid) return View("Form", vm);
        string? last = await db.Customers.MaxAsync(c => c.Id);
        db.Customers.Add(new Customer
        {
            Id = Ids.Next(last, IdPrefix.Customer),
            Name = vm.Name.Trim(),
            Email = email,
            Phone = phone,
            PasswordHash = hp.HashPassword(vm.Password!),
            EmailConfirmed = vm.EmailConfirmed
        });
        await db.SaveChangesAsync();
        TempData["Success"] = "Customer created.";
        return RedirectToAction(nameof(Index));
    }
    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var c = await db.Customers.FindAsync(id);
        if (c == null) return NotFound();
        return View("Form", new CustomerFormVM
        {
            Id = c.Id,
            Name = c.Name,
            Email = c.Email,
            Phone = c.Phone,
            EmailConfirmed = c.EmailConfirmed
        });
    }
    [HttpPost]
    public async Task<IActionResult> Edit(CustomerFormVM vm)
    {
        var c = await db.Customers.FindAsync(vm.Id);
        if (c == null) return NotFound();
        var email = vm.Email.Trim().ToLower();
        var pwError = PasswordCheck.Validate(vm.Password, required: false);
        if (pwError != null) ModelState.AddModelError(nameof(vm.Password), pwError);
        if (!hp.TryNormalizePhone(vm.Phone, out var phone))
            ModelState.AddModelError(nameof(vm.Phone), "Enter a valid phone number, e.g. +60 12-345 6789.");
        if (ModelState.IsValid && await EmailTakenAsync(email, c.Id))
            ModelState.AddModelError(nameof(vm.Email), "That email is already registered.");
        if (!ModelState.IsValid) return View("Form", vm);
        c.Name = vm.Name.Trim();
        c.Email = email;
        c.Phone = phone;
        c.EmailConfirmed = vm.EmailConfirmed;
        if (!string.IsNullOrEmpty(vm.Password))
        {
            c.PasswordHash = hp.HashPassword(vm.Password);
            c.ResetTokenHash = null;
            c.ResetTokenExpires = null;
        }
        await db.SaveChangesAsync();
        TempData["Success"] = "Customer updated.";
        return RedirectToAction(nameof(Index));
    }
    [HttpPost]
    public async Task<IActionResult> Delete(string id)
    {
        var c = await db.Customers.Include(x => x.Pets).ThenInclude(p => p.Photos)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (await db.Appointments.AnyAsync(a => a.CustomerId == id))
        {
            TempData["Error"] = $"{c.Name} has appointments and cannot be deleted.";
            return RedirectToAction(nameof(Index));
        }
        var petFiles = c.Pets.SelectMany(p => p.Photos).Select(f => f.FileName).ToList();
        var photo = c.PhotoURL;
        db.Customers.Remove(c);
        await db.SaveChangesAsync();
        foreach (var f in petFiles) hp.DeletePhoto(f, PetFolder);
        hp.DeletePhoto(photo, PhotoFolder);
        TempData["Success"] = "Customer deleted.";
        return RedirectToAction(nameof(Index));
    }
    private static (string sort, string dir) NormalizeSort(string? sort, string? dir, string fallback)
    {
        sort = string.IsNullOrWhiteSpace(sort) ? fallback : sort.Trim().ToLowerInvariant();
        dir = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc";
        return (sort, dir);
    }
    private async Task<bool> EmailTakenAsync(string email, string? exceptCustomerId) =>
        await db.Customers.AnyAsync(c => c.Email == email && c.Id != exceptCustomerId)
        || await db.Staff.AnyAsync(s => s.Email == email);
}
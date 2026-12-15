using PawCare.Extensions;
namespace PawCare.Controllers;

[Authorize(Roles = AppRoles.StaffOrAdmin)]
public class ManageStaffController(Database db, Helper hp) : Controller
{
    private bool IsAdmin => User.IsInRole(AppRoles.Admin);
    public async Task<IActionResult> Index(string? q, string? role, string? sort, string? dir)
    {
        q = q?.Trim();
        role = role?.Trim();
        (sort, dir) = NormalizeSort(sort, dir, "role");

        var query = db.Staff.AsQueryable();
        if (!string.IsNullOrEmpty(q))
            query = query.Where(s => s.Name.Contains(q) || s.Email.Contains(q)
                                  || s.Id == q || (s.Phone != null && s.Phone.Contains(q)));
        if (!string.IsNullOrEmpty(role))
            query = query.Where(s => s.Role == role);

        query = (sort, dir == "desc") switch
        {
            ("id", false) => query.OrderBy(s => s.Id),
            ("id", true) => query.OrderByDescending(s => s.Id),
            ("name", false) => query.OrderBy(s => s.Name),
            ("name", true) => query.OrderByDescending(s => s.Name),
            ("email", false) => query.OrderBy(s => s.Email),
            ("email", true) => query.OrderByDescending(s => s.Email),
            ("phone", false) => query.OrderBy(s => s.Phone),
            ("phone", true) => query.OrderByDescending(s => s.Phone),
            ("login", false) => query.OrderBy(s => s.PasswordHash == null || s.PasswordHash == "").ThenBy(s => s.Name),
            ("login", true) => query.OrderByDescending(s => s.PasswordHash == null || s.PasswordHash == "").ThenBy(s => s.Name),
            ("role", true) => query.OrderByDescending(s => s.Role).ThenBy(s => s.Name),
            _ => query.OrderBy(s => s.Role).ThenBy(s => s.Name),
        };

        ViewData["Q"] = q;
        ViewData["Role"] = role;
        ViewData["Sort"] = sort;
        ViewData["Dir"] = dir;
        ViewData["Me"] = User.AccountId();
        var list = await query.ToListAsync();
        if (Request.IsAjax())
            return PartialView("_StaffList", list);
        return View(list);
    }
    [HttpGet]
    public IActionResult Create() => View("Form", new StaffFormVM { CanSetRole = IsAdmin });
    [HttpPost]
    public async Task<IActionResult> Create(StaffFormVM vm)
    {
        vm.CanSetRole = IsAdmin;
        var email = vm.Email.Trim().ToLower();
        if (!IsAdmin && vm.Role != AppRoles.Staff)
            ModelState.AddModelError(nameof(vm.Role), "Only an admin can create admin accounts.");
        var pwError = PasswordCheck.Validate(vm.Password, required: true);
        if (pwError != null) ModelState.AddModelError(nameof(vm.Password), pwError);
        if (!hp.TryNormalizePhone(vm.Phone, out var phone))
            ModelState.AddModelError(nameof(vm.Phone), "Enter a valid phone number, e.g. +60 12-345 6789.");
        if (ModelState.IsValid && await EmailTakenAsync(email, null))
            ModelState.AddModelError(nameof(vm.Email), "That email is already registered.");
        if (!ModelState.IsValid) return View("Form", vm);
        var prefix = IdPrefix.Staff;
        string? last = await db.Staff.Where(s => s.Id.StartsWith("S")).MaxAsync(s => s.Id);
        db.Staff.Add(new Staff
        {
            Id = Ids.Next(last, prefix),
            Name = vm.Name.Trim(),
            Email = email,
            Phone = phone,
            Role = vm.Role,
            PasswordHash = hp.HashPassword(vm.Password!)
        });
        await db.SaveChangesAsync();
        TempData["Success"] = "Staff account created.";
        return RedirectToAction(nameof(Index));
    }
    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var s = await db.Staff.FindAsync(id);
        if (s == null) return NotFound();
        if (s.Role == AppRoles.Admin && !IsAdmin) return Denied();
        return View("Form", new StaffFormVM
        {
            Id = s.Id,
            Name = s.Name,
            Email = s.Email,
            Phone = s.Phone,
            Role = s.Role,
            CanSetRole = IsAdmin
        });
    }
    [HttpPost]
    public async Task<IActionResult> Edit(StaffFormVM vm)
    {
        var s = await db.Staff.FindAsync(vm.Id);
        if (s == null) return NotFound();
        if (s.Role == AppRoles.Admin && !IsAdmin) return Denied();
        vm.CanSetRole = IsAdmin;
        var isSelf = s.Id == User.AccountId();
        var email = vm.Email.Trim().ToLower();
        if (vm.Role != s.Role)
        {
            if (!IsAdmin) ModelState.AddModelError(nameof(vm.Role), "Only an admin can change roles.");
            else if (isSelf) ModelState.AddModelError(nameof(vm.Role), "You cannot change your own role.");
        }
        var pwError = PasswordCheck.Validate(vm.Password, required: false);
        if (pwError != null) ModelState.AddModelError(nameof(vm.Password), pwError);
        if (!hp.TryNormalizePhone(vm.Phone, out var phone))
            ModelState.AddModelError(nameof(vm.Phone), "Enter a valid phone number, e.g. +60 12-345 6789.");
        if (ModelState.IsValid && await EmailTakenAsync(email, s.Id))
            ModelState.AddModelError(nameof(vm.Email), "That email is already registered.");
        if (!ModelState.IsValid) return View("Form", vm);
        s.Name = vm.Name.Trim();
        s.Email = email;
        s.Phone = phone;
        s.Role = vm.Role;
        if (!string.IsNullOrEmpty(vm.Password))
        {
            s.PasswordHash = hp.HashPassword(vm.Password);
            s.ResetTokenHash = null;
            s.ResetTokenExpires = null;
        }
        await db.SaveChangesAsync();
        if (isSelf) hp.RefreshSignIn(s.Id, s.Name, s.Email, s.Role);
        TempData["Success"] = "Staff account updated.";
        return RedirectToAction(nameof(Index));
    }
    [HttpPost]
    public async Task<IActionResult> Delete(string id)
    {
        var s = await db.Staff.FindAsync(id);
        if (s == null) return NotFound();
        if (s.Id == User.AccountId())
            TempData["Error"] = "You cannot delete your own account.";
        else if (s.Role == AppRoles.Admin && !IsAdmin)
            TempData["Error"] = "Only an admin can delete an admin account.";
        else if (await db.Appointments.AnyAsync(a => a.StaffId == id))
            TempData["Error"] = $"{s.Name} has appointments and cannot be deleted.";
        else
        {
            db.Staff.Remove(s);
            await db.SaveChangesAsync();
            TempData["Success"] = "Staff account deleted.";
        }
        return RedirectToAction(nameof(Index));
    }
    private static (string sort, string dir) NormalizeSort(string? sort, string? dir, string fallback)
    {
        sort = string.IsNullOrWhiteSpace(sort) ? fallback : sort.Trim().ToLowerInvariant();
        dir = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc";
        return (sort, dir);
    }
    private IActionResult Denied()
    {
        TempData["Error"] = "Only an admin can edit an admin account.";
        return RedirectToAction(nameof(Index));
    }
    private async Task<bool> EmailTakenAsync(string email, string? exceptStaffId) =>
        await db.Staff.AnyAsync(s => s.Email == email && s.Id != exceptStaffId)
        || await db.Customers.AnyAsync(c => c.Email == email);
}
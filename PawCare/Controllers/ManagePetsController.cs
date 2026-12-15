using Microsoft.AspNetCore.Mvc.Rendering;
using PawCare.Extensions;
namespace PawCare.Controllers;

[Authorize(Roles = AppRoles.StaffOrAdmin)]
public class ManagePetsController(Database db, Helper hp) : Controller
{
    private const string PhotoFolder = "pets";
    public async Task<IActionResult> Index(string? q, string? customerId, string? type, string? sort, string? dir)
    {
        q = q?.Trim();
        type = type?.Trim();
        (sort, dir) = NormalizeSort(sort, dir, "owner");

        var query = db.Pets.Include(p => p.Customer).Include(p => p.Photos).AsQueryable();
        if (!string.IsNullOrEmpty(q))
            query = query.Where(p => p.Name.Contains(q) || p.Breed.Contains(q) || p.Customer.Name.Contains(q) || p.Id == q);
        if (!string.IsNullOrEmpty(customerId))
            query = query.Where(p => p.CustomerId == customerId);
        if (!string.IsNullOrEmpty(type))
            query = query.Where(p => p.Type == type);

        query = (sort, dir == "desc") switch
        {
            ("id", false) => query.OrderBy(p => p.Id),
            ("id", true) => query.OrderByDescending(p => p.Id),
            ("name", false) => query.OrderBy(p => p.Name),
            ("name", true) => query.OrderByDescending(p => p.Name),
            ("type", false) => query.OrderBy(p => p.Type).ThenBy(p => p.Name),
            ("type", true) => query.OrderByDescending(p => p.Type).ThenBy(p => p.Name),
            ("gender", false) => query.OrderBy(p => p.Gender).ThenBy(p => p.Name),
            ("gender", true) => query.OrderByDescending(p => p.Gender).ThenBy(p => p.Name),
            ("breed", false) => query.OrderBy(p => p.Breed).ThenBy(p => p.Name),
            ("breed", true) => query.OrderByDescending(p => p.Breed).ThenBy(p => p.Name),
            ("owner", true) => query.OrderByDescending(p => p.Customer.Name).ThenBy(p => p.Name),
            _ => query.OrderBy(p => p.Customer.Name).ThenBy(p => p.Name),
        };

        ViewData["Q"] = q;
        ViewData["CustomerId"] = customerId;
        ViewData["Type"] = type;
        ViewData["Sort"] = sort;
        ViewData["Dir"] = dir;
        ViewData["CustomerName"] = string.IsNullOrEmpty(customerId)
            ? null
            : await db.Customers.Where(c => c.Id == customerId).Select(c => c.Name).FirstOrDefaultAsync();

        var list = await query.ToListAsync();
        if (Request.IsAjax())
            return PartialView("_PetList", list);
        return View(list);
    }
    [HttpGet]
    public async Task<IActionResult> Create(string? customerId)
    {
        var vm = new ManagePetVM { CustomerId = customerId };
        await FillOwnersAsync(vm);
        return View("Form", vm);
    }
    [HttpPost]
    public async Task<IActionResult> Create(ManagePetVM vm)
    {
        if (ModelState.IsValid && !await db.Customers.AnyAsync(c => c.Id == vm.CustomerId))
            ModelState.AddModelError(nameof(vm.CustomerId), "Please choose an existing customer.");
        if (ModelState.IsValid && await NameTakenAsync(vm.CustomerId!, vm.Name, null))
            ModelState.AddModelError(nameof(vm.Name), "This customer already has a pet with that name.");
        if (!ModelState.IsValid)
        {
            await FillOwnersAsync(vm);
            return View("Form", vm);
        }
        string? last = await db.Pets.MaxAsync(p => p.Id);
        db.Pets.Add(new Pet
        {
            Id = Ids.Next(last, 'P'),
            Name = vm.Name.Trim(),
            Type = vm.Type,
            Gender = vm.Gender,
            Breed = vm.Breed.Trim(),
            CustomerId = vm.CustomerId!
        });
        await db.SaveChangesAsync();
        TempData["Success"] = "Pet added.";
        return RedirectToAction(nameof(Index), new { customerId = vm.CustomerId });
    }
    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var pet = await db.Pets.Include(p => p.Customer).FirstOrDefaultAsync(p => p.Id == id);
        if (pet == null) return NotFound();
        return View("Form", ToVm(pet));
    }
    [HttpPost]
    public async Task<IActionResult> Edit(ManagePetVM vm)
    {
        var pet = await db.Pets.Include(p => p.Customer).FirstOrDefaultAsync(p => p.Id == vm.Id);
        if (pet == null) return NotFound();
        vm.CustomerId = pet.CustomerId;
        vm.OwnerName = pet.Customer.Name;
        if (ModelState.IsValid && await NameTakenAsync(pet.CustomerId, vm.Name, pet.Id))
            ModelState.AddModelError(nameof(vm.Name), "This customer already has a pet with that name.");
        if (!ModelState.IsValid) return View("Form", vm);
        pet.Name = vm.Name.Trim();
        pet.Type = vm.Type;
        pet.Gender = vm.Gender;
        pet.Breed = vm.Breed.Trim();
        await db.SaveChangesAsync();
        TempData["Success"] = "Pet updated.";
        return RedirectToAction(nameof(Index), new { customerId = pet.CustomerId });
    }
    [HttpPost]
    public async Task<IActionResult> Delete(string id)
    {
        var pet = await db.Pets.Include(p => p.Photos).FirstOrDefaultAsync(p => p.Id == id);
        if (pet == null) return NotFound();
        if (await db.Appointments.AnyAsync(a => a.PetId == id))
        {
            TempData["Error"] = $"{pet.Name} has appointments and cannot be deleted.";
            return RedirectToAction(nameof(Index));
        }
        var files = pet.Photos.Select(p => p.FileName).ToList();
        db.Pets.Remove(pet);
        await db.SaveChangesAsync();
        foreach (var f in files) hp.DeletePhoto(f, PhotoFolder);
        TempData["Success"] = "Pet deleted.";
        return RedirectToAction(nameof(Index));
    }
    private static (string sort, string dir) NormalizeSort(string? sort, string? dir, string fallback)
    {
        sort = string.IsNullOrWhiteSpace(sort) ? fallback : sort.Trim().ToLowerInvariant();
        dir = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc";
        return (sort, dir);
    }
    private static ManagePetVM ToVm(Pet p) => new()
    {
        Id = p.Id,
        Name = p.Name,
        Type = p.Type,
        Gender = p.Gender,
        Breed = p.Breed,
        CustomerId = p.CustomerId,
        OwnerName = p.Customer.Name
    };
    private async Task FillOwnersAsync(ManagePetVM vm) =>
        vm.Owners = await db.Customers.OrderBy(c => c.Name)
            .Select(c => new SelectListItem { Text = c.Name + " (" + c.Email + ")", Value = c.Id })
            .ToListAsync();
    private Task<bool> NameTakenAsync(string customerId, string name, string? exceptId)
    {
        var n = name.Trim();
        return db.Pets.AnyAsync(p => p.CustomerId == customerId && p.Name == n && p.Id != exceptId);
    }
}
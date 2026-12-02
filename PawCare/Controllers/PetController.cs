using PawCare.ViewModels;

namespace PawCare.Controllers;

[Authorize(Roles = AppRoles.Customer)]
public class PetController(Database db, Helper hp) : Controller
{
    private string CustomerId => User.CustomerId()!;

    public async Task<IActionResult> Index()
    {
        var pets = await db.Pets
            .Where(p => p.CustomerId == CustomerId)
            .OrderBy(p => p.Name)
            .ToListAsync();
        return View(pets);
    }

    [HttpGet]
    public IActionResult Create(string? returnUrl)
    {
        FillLists();
        ViewBag.ReturnUrl = returnUrl;
        return View(new PetVM());
    }

    [HttpPost]
    public async Task<IActionResult> Create(PetVM vm, string? returnUrl)
    {
        if (ModelState.IsValid && await NameTakenAsync(vm.Name, null))
            ModelState.AddModelError("Name", "You already have a pet with this name.");

        if (ModelState.IsValid)
        {
            db.Pets.Add(new Pet
            {
                Id = await NextPetIdAsync(),
                Name = vm.Name.Trim(),
                Type = vm.Type,
                Gender = vm.Gender,
                Breed = vm.Breed.Trim(),
                CustomerId = CustomerId
            });
            await db.SaveChangesAsync();

            TempData["Success"] = "Pet added.";
            if (Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl!);
            return RedirectToAction(nameof(Index));
        }

        FillLists();
        ViewBag.ReturnUrl = returnUrl;
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var pet = await db.Pets.FirstOrDefaultAsync(p => p.Id == id && p.CustomerId == CustomerId);
        if (pet == null) return NotFound();

        FillLists();
        return View(new PetVM { Id = pet.Id, Name = pet.Name, Type = pet.Type, Gender = pet.Gender, Breed = pet.Breed });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(PetVM vm)
    {
        var pet = await db.Pets.FirstOrDefaultAsync(p => p.Id == vm.Id && p.CustomerId == CustomerId);
        if (pet == null) return NotFound();

        if (ModelState.IsValid && await NameTakenAsync(vm.Name, vm.Id))
            ModelState.AddModelError("Name", "You already have a pet with this name.");

        if (ModelState.IsValid)
        {
            pet.Name = vm.Name.Trim();
            pet.Type = vm.Type;
            pet.Gender = vm.Gender;
            pet.Breed = vm.Breed.Trim();
            await db.SaveChangesAsync();

            TempData["Success"] = "Pet updated.";
            return RedirectToAction(nameof(Index));
        }

        FillLists();
        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string id)
    {
        var pet = await db.Pets.FirstOrDefaultAsync(p => p.Id == id && p.CustomerId == CustomerId);
        if (pet == null) return NotFound();

        if (await db.Appointments.AnyAsync(a => a.PetId == id))
        {
            TempData["Error"] = $"{pet.Name} has appointments and cannot be deleted.";
            return RedirectToAction(nameof(Index));
        }

        db.Pets.Remove(pet);
        await db.SaveChangesAsync();

        TempData["Success"] = "Pet deleted.";
        return RedirectToAction(nameof(Index));
    }

    private void FillLists()
    {
        ViewBag.TypeList = hp.GetPetTypeList();
        ViewBag.GenderList = hp.GetPetGenderList();
    }

    private async Task<bool> NameTakenAsync(string name, string? exceptId)
    {
        var n = name.Trim();
        return await db.Pets.AnyAsync(p => p.CustomerId == CustomerId && p.Name == n && p.Id != exceptId);
    }

    private async Task<string> NextPetIdAsync()
    {
        var ids = await db.Pets.Select(p => p.Id).ToListAsync();
        var max = ids.Select(i => int.TryParse(i.Substring(1), out var v) ? v : 0).DefaultIfEmpty(0).Max();
        return "P" + (max + 1).ToString("D6");
    }
}
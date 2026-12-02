using PawCare.ViewModels;

namespace PawCare.Controllers;

[Authorize(Roles = AppRoles.Customer)]
public class PetController(Database db, Helper hp) : Controller
{
    private const string PhotoFolder = "pets";   // wwwroot/pets
    private const int MaxPhotos = 5;             // per pet

    private string CustomerId => User.CustomerId()!;

    public async Task<IActionResult> Index()
    {
        var pets = await db.Pets
            .Include(p => p.Photos)
            .Where(p => p.CustomerId == CustomerId)
            .OrderBy(p => p.Name)
            .ToListAsync();
        return View(pets);
    }

    // ------------------------------------------------------------ Create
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
        var files = vm.Photos.Where(f => f.Length > 0).ToList();

        if (ModelState.IsValid && await NameTakenAsync(vm.Name, null))
            ModelState.AddModelError("Name", "You already have a pet with this name.");
        if (ModelState.IsValid)
            ValidatePhotos(files, 0);

        List<string> saved = [];
        if (ModelState.IsValid && !TrySavePhotos(files, saved))
            ModelState.AddModelError("Photos", "A photo could not be processed. Try a different image.");

        if (ModelState.IsValid)
        {
            var pet = new Pet
            {
                Id = await NextPetIdAsync(),
                Name = vm.Name.Trim(),
                Type = vm.Type,
                Gender = vm.Gender,
                Breed = vm.Breed.Trim(),
                CustomerId = CustomerId,
                Photos = saved.Select(f => new PetPhoto { FileName = f }).ToList()
            };
            db.Pets.Add(pet);

            try
            {
                await db.SaveChangesAsync();
            }
            catch
            {
                DeleteFiles(saved);   // do not leave orphan files
                throw;
            }

            TempData["Success"] = "Pet added.";
            if (Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl!);
            return RedirectToAction(nameof(Index));
        }

        FillLists();
        ViewBag.ReturnUrl = returnUrl;
        return View(vm);
    }

    // ------------------------------------------------------------ Edit
    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var pet = await db.Pets.Include(p => p.Photos)
            .FirstOrDefaultAsync(p => p.Id == id && p.CustomerId == CustomerId);
        if (pet == null) return NotFound();

        FillLists();
        ViewBag.Photos = pet.Photos;
        return View(new PetVM { Id = pet.Id, Name = pet.Name, Type = pet.Type, Gender = pet.Gender, Breed = pet.Breed });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(PetVM vm)
    {
        var pet = await db.Pets.Include(p => p.Photos)
            .FirstOrDefaultAsync(p => p.Id == vm.Id && p.CustomerId == CustomerId);
        if (pet == null) return NotFound();

        var files = vm.Photos.Where(f => f.Length > 0).ToList();
        var removing = pet.Photos.Where(p => vm.RemovePhotoIds.Contains(p.Id)).ToList();   // only this pet's photos
        var keepCount = pet.Photos.Count - removing.Count;

        if (ModelState.IsValid && await NameTakenAsync(vm.Name, vm.Id))
            ModelState.AddModelError("Name", "You already have a pet with this name.");
        if (ModelState.IsValid)
            ValidatePhotos(files, keepCount);

        List<string> saved = [];
        if (ModelState.IsValid && !TrySavePhotos(files, saved))
            ModelState.AddModelError("Photos", "A photo could not be processed. Try a different image.");

        if (ModelState.IsValid)
        {
            pet.Name = vm.Name.Trim();
            pet.Type = vm.Type;
            pet.Gender = vm.Gender;
            pet.Breed = vm.Breed.Trim();

            db.PetPhotos.RemoveRange(removing);
            foreach (var f in saved)
                pet.Photos.Add(new PetPhoto { FileName = f });

            try
            {
                await db.SaveChangesAsync();
            }
            catch
            {
                DeleteFiles(saved);
                throw;
            }

            DeleteFiles(removing.Select(p => p.FileName));   // only after the DB save succeeded

            TempData["Success"] = "Pet updated.";
            return RedirectToAction(nameof(Index));
        }

        FillLists();
        ViewBag.Photos = pet.Photos;
        return View(vm);
    }

    // ------------------------------------------------------------ Delete
    [HttpPost]
    public async Task<IActionResult> Delete(string id)
    {
        var pet = await db.Pets.Include(p => p.Photos)
            .FirstOrDefaultAsync(p => p.Id == id && p.CustomerId == CustomerId);
        if (pet == null) return NotFound();

        if (await db.Appointments.AnyAsync(a => a.PetId == id))
        {
            TempData["Error"] = $"{pet.Name} has appointments and cannot be deleted.";
            return RedirectToAction(nameof(Index));
        }

        var files = pet.Photos.Select(p => p.FileName).ToList();
        db.Pets.Remove(pet);   // PetPhotos rows are removed by the cascade
        await db.SaveChangesAsync();
        DeleteFiles(files);

        TempData["Success"] = "Pet deleted.";
        return RedirectToAction(nameof(Index));
    }

    // ------------------------------------------------------------ helpers
    private void FillLists()
    {
        ViewBag.TypeList = hp.GetPetTypeList();
        ViewBag.GenderList = hp.GetPetGenderList();
    }

    // Count limit + type/size/content check of every uploaded file
    private void ValidatePhotos(List<IFormFile> files, int existing)
    {
        if (existing + files.Count > MaxPhotos)
        {
            ModelState.AddModelError("Photos", $"A pet can have at most {MaxPhotos} photos.");
            return;
        }

        foreach (var f in files)
        {
            var error = hp.ValidatePhoto(f);
            if (error != "")
            {
                ModelState.AddModelError("Photos", $"{Path.GetFileName(f.FileName)}: {error}");
                return;
            }
        }
    }

    // Saves all files, or none (already saved ones are deleted if one fails)
    private bool TrySavePhotos(List<IFormFile> files, List<string> saved)
    {
        foreach (var f in files)
        {
            if (!hp.TrySavePhoto(f, PhotoFolder, out var name))
            {
                DeleteFiles(saved);
                saved.Clear();
                return false;
            }
            saved.Add(name);
        }
        return true;
    }

    private void DeleteFiles(IEnumerable<string> files)
    {
        foreach (var f in files) hp.DeletePhoto(f, PhotoFolder);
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
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Rendering;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace PawCare.Controllers;

[Authorize(Roles = AppRoles.StaffOrAdmin)]
public class ManageProductsController(Database db, IWebHostEnvironment env) : Controller
{
    private const string ImageFolder = "images/products";
    private const string ModelFolder = "models";
    private const long MaxImageBytes = 2 * 1024 * 1024;
    private const long MaxModelBytes = 15 * 1024 * 1024;

    public async Task<IActionResult> Index(string? q)
    {
        q = q?.Trim();
        var query = db.Products.Include(p => p.Category).AsQueryable();

        if (!string.IsNullOrEmpty(q))
        {
            query = query.Where(p => p.Name.Contains(q)
                || (p.Description != null && p.Description.Contains(q))
                || p.Category!.Name.Contains(q));
        }

        var rows = await query.OrderBy(p => p.Id).ToListAsync();
        ViewData["Q"] = q;

        //product category pir
        var cats = await db.Categories.OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync();

        var counts = await db.Products
            .GroupBy(p => p.CategoryId)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToListAsync();

        ViewBag.CatChart = cats.Select(c => new
        {
            label = c.Name,
            value = counts.FirstOrDefault(x => x.CategoryId == c.Id)?.Count ?? 0
        }).ToList();

        return View(rows);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var vm = new ProductFormVM();
        await FillCategoriesAsync(vm);
        return View("Form", vm);
    }

    [HttpPost]
    public async Task<IActionResult> Create(ProductFormVM vm)
    {
        if (ModelState.IsValid && !await CategoryExists(vm.CategoryId))
            ModelState.AddModelError(nameof(vm.CategoryId), "Please choose an existing category.");

        ValidateUploads(vm);

        if (!ModelState.IsValid)
        {
            await FillCategoriesAsync(vm);
            return View("Form", vm);
        }

        // Pick the next number by parsing the numeric part, so mixed formats
        // do not collide from string ordering.
        var allIds = await db.Products.Select(p => p.Id).ToListAsync();
        var maxNum = allIds
            .Select(i => int.TryParse(i.Length > 1 ? i[1..] : "", out var v) ? v : 0)
            .DefaultIfEmpty(0).Max();

        var product = new Product
        {
            Id = "P" + (maxNum + 1).ToString("D6"),
            Name = vm.Name.Trim(),
            Description = vm.Description?.Trim(),
            Price = vm.Price,
            Stock = vm.Stock,
            CategoryId = vm.CategoryId!
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        await SaveAssetsAsync(vm, product.Id);

        TempData["Success"] = "Product added.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var p = await db.Products.Include(x => x.Category).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();

        var vm = ToVm(p);
        await FillCategoriesAsync(vm);
        return View("Form", vm);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(ProductFormVM vm)
    {
        var p = await db.Products.FirstOrDefaultAsync(x => x.Id == vm.Id);
        if (p == null) return NotFound();

        if (ModelState.IsValid && !await CategoryExists(vm.CategoryId))
            ModelState.AddModelError(nameof(vm.CategoryId), "Please choose an existing category.");

        ValidateUploads(vm);

        if (!ModelState.IsValid)
        {
            await FillCategoriesAsync(vm);
            return View("Form", vm);
        }

        p.Name = vm.Name.Trim();
        p.Description = vm.Description?.Trim();
        p.Price = vm.Price;
        p.Stock = vm.Stock;
        p.CategoryId = vm.CategoryId!;
        await db.SaveChangesAsync();

        await SaveAssetsAsync(vm, p.Id, replaceExisting: true);

        TempData["Success"] = "Product updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string id)
    {
        var p = await db.Products.FindAsync(id);
        if (p == null) return NotFound();

        // A product that appears in any past order must not be hard-deleted:
        // the OrderItem snapshot has to stay so old receipts keep their data.
        bool referenced = await db.OrderItems.AnyAsync(i => i.ProductId == id);
        if (referenced)
        {
            TempData["Error"] = "This product has been bought before, so it cannot be deleted (past order records must stay). You can lower its stock to 0 to stop selling it.";
            return RedirectToAction(nameof(Index));
        }

        db.Products.Remove(p);
        await db.SaveChangesAsync();

        DeleteAsset(ImageFolder, id + ".png");
        DeleteAsset(ModelFolder, id + ".glb");

        TempData["Success"] = "Product deleted.";
        return RedirectToAction(nameof(Index));
    }

    // ---------- Upload validation and saving ----------

    private void ValidateUploads(ProductFormVM vm)
    {
        if (vm.Photo is { Length: > 0 })
        {
            var ext = Path.GetExtension(vm.Photo.FileName).ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg"))
                ModelState.AddModelError(nameof(vm.Photo), "Only PNG or JPG product images are allowed.");
            else if (vm.Photo.Length > MaxImageBytes)
                ModelState.AddModelError(nameof(vm.Photo), "Image cannot be larger than 2MB.");
        }

        if (vm.ModelFile is { Length: > 0 })
        {
            if (Path.GetExtension(vm.ModelFile.FileName).ToLowerInvariant() != ".glb")
                ModelState.AddModelError(nameof(vm.ModelFile), "Only .glb 3D model files are allowed.");
            else if (vm.ModelFile.Length > MaxModelBytes)
                ModelState.AddModelError(nameof(vm.ModelFile), "Model cannot be larger than 15MB.");
        }
    }

    private async Task SaveAssetsAsync(ProductFormVM vm, string id, bool replaceExisting = false)
    {
        if (vm.Photo is { Length: > 0 })
        {
            if (replaceExisting) DeleteAsset(ImageFolder, id + ".png");
            await SaveImageAsync(vm.Photo, id);
        }

        if (vm.ModelFile is { Length: > 0 })
        {
            if (replaceExisting) DeleteAsset(ModelFolder, id + ".glb");
            await SaveModelAsync(vm.ModelFile, id);
        }
    }

    private async Task SaveImageAsync(IFormFile f, string id)
    {
        var dir = Path.Combine(env.WebRootPath, ImageFolder);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, id + ".png");

        await using var src = f.OpenReadStream();
        using var img = Image.Load(src);
        img.Mutate(x => x.Resize(new ResizeOptions { Size = new Size(300, 300), Mode = ResizeMode.Max }));
        await img.SaveAsPngAsync(path);
    }

    private async Task SaveModelAsync(IFormFile f, string id)
    {
        var dir = Path.Combine(env.WebRootPath, ModelFolder);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, id + ".glb");

        await using var fs = System.IO.File.Create(path);
        await f.CopyToAsync(fs);
    }

    private void DeleteAsset(string folder, string file)
    {
        var path = Path.Combine(env.WebRootPath, folder, Path.GetFileName(file));
        if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
    }

    private static ProductFormVM ToVm(Product p) => new()
    {
        Id = p.Id,
        Name = p.Name,
        Description = p.Description,
        Price = p.Price,
        Stock = p.Stock,
        CategoryId = p.CategoryId
    };

    private async Task FillCategoriesAsync(ProductFormVM vm) =>
        vm.Categories = await db.Categories.OrderBy(c => c.Name)
            .Select(c => new SelectListItem { Text = c.Name, Value = c.Id })
            .ToListAsync();

    private Task<bool> CategoryExists(string? id) =>
        db.Categories.AnyAsync(c => c.Id == id);
}

using Microsoft.AspNetCore.Mvc.Rendering;

namespace PawCare.Controllers;

[Authorize(Roles = AppRoles.StaffOrAdmin)]
public class ManageProductsController(Database db) : Controller
{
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

        if (!ModelState.IsValid)
        {
            await FillCategoriesAsync(vm);
            return View("Form", vm);
        }

        string? last = await db.Products.MaxAsync(p => p.Id);
        db.Products.Add(new Product
        {
            Id = Ids.Next(last, 'P'),
            Name = vm.Name.Trim(),
            Description = vm.Description?.Trim(),
            Price = vm.Price,
            Stock = vm.Stock,
            CategoryId = vm.CategoryId!
        });
        await db.SaveChangesAsync();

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

        TempData["Success"] = "Product updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string id)
    {
        var p = await db.Products.FindAsync(id);
        if (p == null) return NotFound();

        db.Products.Remove(p);
        await db.SaveChangesAsync();

        TempData["Success"] = "Product deleted.";
        return RedirectToAction(nameof(Index));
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

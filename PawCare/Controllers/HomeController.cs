using PawCare.Extensions;

namespace PawCare.Controllers;

public class HomeController(Database db, IWebHostEnvironment env) : Controller
{
    // GET: Home/Index
    public IActionResult Index()
    {
        return View();
    }

    // GET: Home/Services
    public IActionResult Services(string? name)
    {
        name = name?.Trim() ?? "";

        var services = db.ServicePackages
            .Include(s => s.Category)
            .Where(s => s.Name.Contains(name)
                     || (s.Description != null && s.Description.Contains(name)))
            .OrderBy(s => s.CategoryId)
            .ThenBy(s => s.Name)
            .ToList();

        ViewData["Q"] = name;

        // ajax
        if (Request.IsAjax())
            return PartialView("_ServiceList", services);

        return View(services);
    }

    // GET: Home/Products
    public IActionResult Products(string? q, string? categoryId, decimal? minPrice, decimal? maxPrice)
    {
        q = q?.Trim() ?? "";

        var query = db.Products.Include(p => p.Category).AsQueryable();

        if (!string.IsNullOrEmpty(q))
            query = query.Where(p => p.Name.Contains(q)
                                  || (p.Description != null && p.Description.Contains(q)));
        if (!string.IsNullOrEmpty(categoryId))
            query = query.Where(p => p.CategoryId == categoryId);
        if (minPrice.HasValue)
            query = query.Where(p => p.Price >= minPrice.Value);
        if (maxPrice.HasValue)
            query = query.Where(p => p.Price <= maxPrice.Value);

        ViewData["Q"] = q;
        ViewData["CategoryId"] = categoryId;
        ViewData["MinPrice"] = minPrice;
        ViewData["MaxPrice"] = maxPrice;
        ViewBag.Categories = db.Categories
                               .Where(c => c.Products.Any())
                               .OrderBy(c => c.Id)
                               .ToList();
        LoadProductAssets();

        var list = query.OrderBy(p => p.Price).ToList();

        if (Request.IsAjax())
            return PartialView("_ProductList", list);

        return View(list);
    }

    // GET: Home/About
    public IActionResult About()
    {
        return View();
    }

    // GET: Home/Contact
    public IActionResult Contact()
    {
        return View();
    }

    // Product id -> file name maps, used by _ProductList for the thumbnail and the 3D button.
    private void LoadProductAssets()
    {
        ViewBag.ProductPics = FileIds("images/products", ".png");
        ViewBag.Models = FileIds("models", ".glb");
    }

    private string[] FileIds(string folder, string ext)
    {
        var dir = Path.Combine(env.WebRootPath, folder);
        if (!Directory.Exists(dir))
            return [];

        return Directory.GetFiles(dir, "*" + ext)
                        .Select(f => Path.GetFileNameWithoutExtension(f)!)
                        .ToArray();
    }
}

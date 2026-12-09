namespace PawCare.Extensions;

/// <summary>
/// Sample catalogue rows so the Products page has something to show on a
/// fresh database. Runs once: if Products already has rows it does nothing,
/// so it is safe to call on every start.
/// </summary>
public static class SeedExt
{
    public static void SeedCatalogue(this Database db)
    {
        if (db.Products.Any())
            return;

        var categories = new[]
        {
            new Category { Id = "C002", Name = "Shampoo and soap" },
            new Category { Id = "C003", Name = "Brushes and combs" },
            new Category { Id = "C004", Name = "Food and treats" },
            new Category { Id = "C005", Name = "Toys" },
        };

        foreach (var c in categories)
        {
            if (!db.Categories.Any(x => x.Id == c.Id))
                db.Categories.Add(c);
        }

        db.Products.AddRange(
            new Product { Id = "P000001", Name = "Gentle pet shampoo 500ml", Description = "Low-foam shampoo for sensitive skin.", Price = 25m, Stock = 30, CategoryId = "C002" },
            new Product { Id = "P000002", Name = "Oatmeal conditioner 300ml", Description = "Soothes itchy skin after bathing.", Price = 32m, Stock = 15, CategoryId = "C002" },
            new Product { Id = "P000003", Name = "Slicker brush", Description = "Removes loose hair and mats.", Price = 18m, Stock = 40, CategoryId = "C003" },
            new Product { Id = "P000004", Name = "Metal comb", Description = "Fine teeth for face and paws.", Price = 12m, Stock = 25, CategoryId = "C003" },
            new Product { Id = "P000005", Name = "Dental chew pack", Description = "Daily chew for cleaner teeth.", Price = 22m, Stock = 50, CategoryId = "C004" },
            new Product { Id = "P000006", Name = "Cat teaser toy", Description = "Feather wand for active cats.", Price = 15m, Stock = 20, CategoryId = "C005" });

        db.SaveChanges();
    }

    /// <summary>
    /// The migrations insert the three service packages with a NULL description.
    /// This fills the empty text once, so the Services page has something to show
    /// on both the current database and a fresh one. Rows that already have text
    /// are left alone.
    /// </summary>
    public static void SeedServiceText(this Database db)
    {
        var text = new Dictionary<string, string>
        {
            ["SP00001"] = "Warm bath with gentle shampoo, a full blow-dry and brush-out. Good for routine upkeep every 4 to 6 weeks.",
            ["SP00002"] = "Bath, haircut and style with clipper and scissors, plus ear, nail and paw care. Suits long or curly coats.",
            ["SP00003"] = "Relaxing spa soak with nail trim, ear clean and a paw balm finish. A gentle add-on for senior or anxious pets.",
        };

        var changed = false;

        foreach (var pair in text)
        {
            var pkg = db.ServicePackages.FirstOrDefault(p => p.Id == pair.Key);
            if (pkg != null && string.IsNullOrWhiteSpace(pkg.Description))
            {
                pkg.Description = pair.Value;
                changed = true;
            }
        }

        if (changed)
            db.SaveChanges();
    }
}

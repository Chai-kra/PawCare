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
            new Product { Id = "P001", Name = "Gentle pet shampoo 500ml", Description = "Low-foam shampoo for sensitive skin.", Price = 25m, Stock = 30, CategoryId = "C002" },
            new Product { Id = "P002", Name = "Oatmeal conditioner 300ml", Description = "Soothes itchy skin after bathing.", Price = 32m, Stock = 15, CategoryId = "C002" },
            new Product { Id = "P003", Name = "Slicker brush", Description = "Removes loose hair and mats.", Price = 18m, Stock = 40, CategoryId = "C003" },
            new Product { Id = "P004", Name = "Metal comb", Description = "Fine teeth for face and paws.", Price = 12m, Stock = 25, CategoryId = "C003" },
            new Product { Id = "P005", Name = "Dental chew pack", Description = "Daily chew for cleaner teeth.", Price = 22m, Stock = 50, CategoryId = "C004" },
            new Product { Id = "P006", Name = "Cat teaser toy", Description = "Feather wand for active cats.", Price = 15m, Stock = 20, CategoryId = "C005" });

        db.SaveChanges();
    }
}

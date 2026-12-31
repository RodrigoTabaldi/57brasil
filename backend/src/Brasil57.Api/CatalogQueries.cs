using Brasil57.Domain;
using Brasil57.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Brasil57.Api;

internal static class CatalogQueries
{
    internal static bool HasVerifiedPrice(Product product) => product.Published && !product.Inactive && product.Price > 0 && ProductPublicationPolicy.ValidReference(product.PriceSourceReference);
    internal static bool IsPublicConsultation(Product product) => !product.Inactive && product.CatalogVisible && product.Sku.StartsWith("57BR-", StringComparison.Ordinal) && !HasVerifiedPrice(product);
    internal static bool Valid(string? q, decimal? minPrice, decimal? maxPrice) =>
        q?.Length is not > 120 && minPrice is not < 0 && maxPrice is not < 0 &&
        (minPrice is null || maxPrice is null || maxPrice >= minPrice);

    internal static string ContainsPattern(string value) =>
        $"%{value.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";

    internal static IQueryable<Product> Purchasable(StoreDbContext db) =>
        db.Products.AsNoTracking().Where(x => x.Published && !x.Inactive && x.Price > 0 && x.PriceSourceReference != null && x.PriceSourceReference.Trim().Length >= 5);

    internal static IQueryable<Product> Filter(StoreDbContext db, string? q, string? category, string? brand, string? vehicleType,
        Guid? vehicleVersion, int? year, decimal? minPrice, decimal? maxPrice)
    {
        var query = Purchasable(db);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            var pattern = ContainsPattern(term);
            query = query.Where(x =>
                EF.Functions.ToTsVector("portuguese",
                    x.Name + " " + x.Sku + " " + (x.ManufacturerCode ?? "") + " " + (x.VehicleMake ?? "") + " " + (x.ShortDescription ?? "") + " " + (x.Description ?? ""))
                    .Matches(EF.Functions.PlainToTsQuery("portuguese", term)) ||
                EF.Functions.ILike(x.Name, pattern, "\\") || EF.Functions.ILike(x.Sku, pattern, "\\") ||
                (x.ManufacturerCode != null && EF.Functions.ILike(x.ManufacturerCode, pattern, "\\")) ||
                (x.ShortDescription != null && EF.Functions.ILike(x.ShortDescription, pattern, "\\")) ||
                (x.Description != null && EF.Functions.ILike(x.Description, pattern, "\\")) ||
                EF.Functions.ILike(x.Brand.Name, pattern, "\\") || EF.Functions.ILike(x.Category.Name, pattern, "\\"));
        }
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.Category.Slug == category || (x.Category.Parent != null && x.Category.Parent.Slug == category));
        if (!string.IsNullOrWhiteSpace(vehicleType))
        {
            query = query.Where(x => x.CompatibilitySourceReference != null && x.CompatibilitySourceReference.Trim().Length >= 5 && x.VehicleFamilies.Contains(vehicleType));
        }
        if (!string.IsNullOrWhiteSpace(brand)) query = query.Where(x => x.Brand.Slug == brand);
        if (vehicleVersion is not null)
        {
            query = year is null
                ? query.Where(x => x.CompatibilitySourceReference != null && x.CompatibilitySourceReference.Trim().Length >= 5 &&
                    db.ProductApplications.Any(a => a.ProductId == x.Id && a.VehicleVersionId == vehicleVersion))
                : query.Where(x => x.CompatibilitySourceReference != null && x.CompatibilitySourceReference.Trim().Length >= 5 &&
                    db.ProductApplications.Any(a => a.ProductId == x.Id && a.VehicleVersionId == vehicleVersion && a.StartYear <= year && a.EndYear >= year));
        }
        if (minPrice is not null) query = query.Where(x => x.Price >= minPrice);
        if (maxPrice is not null) query = query.Where(x => x.Price <= maxPrice);
        return query;
    }
}

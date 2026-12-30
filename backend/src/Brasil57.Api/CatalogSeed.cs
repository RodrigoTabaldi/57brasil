using Brasil57.Domain;
using Brasil57.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Brasil57.Api;

public static class CatalogSeed
{
    public static async Task EnsureProductsAsync(StoreDbContext db, CancellationToken ct = default)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "catalog-products.json");
        var products = JsonSerializer.Deserialize<List<InitialProduct>>(await File.ReadAllTextAsync(path, ct), JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException("Catálogo inicial inválido.");
        var activeSkus = products.Select(x => x.Sku).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existing = await db.Products.Include(x => x.Category).Include(x => x.Images).ToDictionaryAsync(x => x.Sku, StringComparer.OrdinalIgnoreCase, ct);
        var categories = await db.Categories.ToDictionaryAsync(x => x.Slug, ct);
        var brands = await db.Brands.ToDictionaryAsync(x => x.Slug, ct);

        // Retira itens demonstrativos antigos (não publicados) que não fazem mais parte do catálogo real.
        foreach (var stale in existing.Values)
        {
            if (!stale.Published && stale.Sku.StartsWith("57BR-", StringComparison.OrdinalIgnoreCase) && !activeSkus.Contains(stale.Sku))
            {
                stale.Inactive = true;
                stale.CatalogVisible = false;
            }
        }

        var processed = 0;
        foreach (var item in products)
        {
            var categorySlug = PartTypeSeed.Slug(item.Category);
            if (!categories.TryGetValue(categorySlug, out var category))
                categories[categorySlug] = category = new Category { Name = item.Category, Slug = categorySlug };
            var subcategorySlug = $"{categorySlug}-{PartTypeSeed.Slug(item.Subcategory)}";
            if (!categories.TryGetValue(subcategorySlug, out var subcategory))
                categories[subcategorySlug] = subcategory = new Category { Name = item.Subcategory, Slug = subcategorySlug, Parent = category };
            else if (subcategory.Parent != category && subcategory.ParentId != category.Id)
                throw new InvalidOperationException($"Subcategoria com hierarquia conflitante: {subcategorySlug}");
            var brandSlug = PartTypeSeed.Slug(item.Brand);
            if (!brands.TryGetValue(brandSlug, out var brand))
                brands[brandSlug] = brand = new Brand { Name = item.Brand, Slug = brandSlug };
            var vehicleMake = string.IsNullOrWhiteSpace(item.VehicleMake) ? null : item.VehicleMake.Trim();
            var vehicleMakeSlug = vehicleMake is null ? null : PartTypeSeed.Slug(vehicleMake);
            var imageUrl = string.IsNullOrWhiteSpace(item.ImageUrl) ? "/products/lanterna-traseira-padrao.svg" : item.ImageUrl.Trim();
            var imageAlt = string.IsNullOrWhiteSpace(item.ImageUrl) ? $"Imagem ilustrativa de {item.Name}" : item.Name;

            if (existing.TryGetValue(item.Sku, out var product))
            {
                if (!product.Published)
                {
                    product.Name = item.Name;
                    product.ManufacturerCode = item.ManufacturerCode;
                    product.Category = subcategory;
                    product.Brand = brand;
                    product.VehicleMake = vehicleMake;
                    product.VehicleMakeSlug = vehicleMakeSlug;
                    product.Inactive = false;
                    product.CatalogVisible = true;
                    var primaryImage = product.Images.OrderBy(i => i.SortOrder).FirstOrDefault();
                    if (primaryImage is null)
                        product.Images.Add(new ProductImage { Url = imageUrl, AltText = imageAlt, SortOrder = 0 });
                    else
                    {
                        primaryImage.Url = imageUrl;
                        primaryImage.AltText = imageAlt;
                    }
                    if (++processed % 250 == 0) await db.SaveChangesAsync(ct);
                }
                continue;
            }

            var shortDesc = vehicleMake is null or "Universal"
                ? $"{item.Subcategory} — Fabricante: {item.Brand}. Confirme aplicação e disponibilidade antes da compra."
                : $"{item.Subcategory} para {vehicleMake} — Fabricante: {item.Brand}. Confirme aplicação e disponibilidade antes da compra.";
            var description = $"{item.Name}. Código de referência: {item.ManufacturerCode}. Fabricante: {item.Brand}. Unidade: {item.Unit}. Fonte de cadastro: Carrolândia Dist. de Peças Ltda (07/12/2026). Preço e disponibilidade sob consulta.";

            db.Products.Add(new Product { Name = item.Name, Slug = item.Sku.ToLowerInvariant(), Sku = item.Sku,
                ManufacturerCode = item.ManufacturerCode, Category = subcategory, Brand = brand,
                VehicleMake = vehicleMake, VehicleMakeSlug = vehicleMakeSlug,
                Price = item.ReferencePrice,
                Published = false, CatalogVisible = true, ShortDescription = shortDesc,
                Description = description,
                Inventory = new InventoryItem { OnHand = 0 },
                Images = [new ProductImage { Url = imageUrl, AltText = imageAlt, SortOrder = 0 }] });
            if (++processed % 250 == 0) await db.SaveChangesAsync(ct);
        }
        await db.SaveChangesAsync(ct);
    }

    private sealed record InitialProduct(
        string Sku,
        string Category,
        string Subcategory,
        string Brand,
        string ManufacturerCode,
        string Name,
        decimal ReferencePrice,
        string Unit,
        string? VehicleMake = null,
        string? VehicleModel = null,
        string? ImageGroup = null,
        string? RawDescription = null,
        string? ImageUrl = null);
    private static readonly (string Name, string Slug)[] Departments =
    [
        ("Carros", "carros"), ("Caminhonetes e SUVs", "caminhonetes-e-suvs"),
        ("Caminhões e veículos pesados", "caminhoes-e-veiculos-pesados"),
        ("Motocicletas", "motocicletas"), ("Motor", "motor"),
        ("Suspensão e direção", "suspensao-e-direcao"), ("Freios", "freios"),
        ("Pneus e rodas", "pneus-e-rodas"), ("Sistema elétrico", "sistema-eletrico"),
        ("Iluminação", "iluminacao"), ("Transmissão e câmbio", "transmissao-e-cambio"),
        ("Filtros", "filtros"), ("Ignição", "ignicao"),
        ("Arrefecimento", "arrefecimento"), ("Escapamento", "escapamento"),
        ("Carroceria", "carroceria"), ("Acessórios automotivos", "acessorios-automotivos"),
        ("Áudio e vídeo", "audio-e-video"), ("Manutenção e ferramentas", "manutencao-e-ferramentas"),
        ("Lubrificantes e fluidos", "lubrificantes-e-fluidos"), ("Kits automotivos", "kits-automotivos")
    ];

    public static async Task EnsureDepartmentsAsync(StoreDbContext db)
    {
        var existing = await db.Categories.Select(x => x.Slug).ToListAsync();
        var slugs = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, slug) in Departments)
            if (!slugs.Contains(slug)) db.Categories.Add(new Category { Name = name, Slug = slug });
        await db.SaveChangesAsync();
    }

    public static async Task EnsureCatalogDraftsAsync(StoreDbContext db)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "catalog-drafts.json");
        var drafts = JsonSerializer.Deserialize<List<CatalogDraft>>(await File.ReadAllTextAsync(path), JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException("Catálogo inicial inválido.");
        var existingProducts = await db.Products.Where(x => x.CatalogVisible && !x.Published).ToDictionaryAsync(x => x.Slug);
        var categories = await db.Categories.ToDictionaryAsync(x => x.Name, x => x.Id);
        var brand = await db.Brands.FirstOrDefaultAsync(x => x.Slug == "marca-a-confirmar");
        if (brand is null) { brand = new Brand { Name = "Marca a confirmar", Slug = "marca-a-confirmar" }; db.Brands.Add(brand); }
        foreach (var draft in drafts)
        {
            if (existingProducts.TryGetValue(draft.Slug, out var existing))
            {
                if (existing.Sku == $"CAT-{draft.Slug.ToUpperInvariant()}") existing.VehicleFamilies = draft.VehicleFamilies;
                continue;
            }
            if (await db.Products.AnyAsync(x => x.Slug == draft.Slug)) continue;
            if (!categories.TryGetValue(draft.Group, out var categoryId)) throw new InvalidOperationException($"Categoria ausente: {draft.Group}");
            db.Products.Add(new Product
            {
                Name = draft.Name, Slug = draft.Slug, Sku = $"CAT-{draft.Slug.ToUpperInvariant()}",
                ShortDescription = draft.Description, Description = draft.Description,
                CategoryId = categoryId, Brand = brand, Price = 0, Published = false, CatalogVisible = true, VehicleFamilies = draft.VehicleFamilies,
                Inventory = new InventoryItem { OnHand = 0 },
                Images = [new ProductImage { Url = $"/demo-products/{draft.Slug}.png", AltText = $"Imagem de referência de {draft.Name}", SortOrder = 0 }]
            });
        }
        await db.SaveChangesAsync();
    }

    private sealed record CatalogDraft(string Slug, string Name, string Group, string Description, string[] VehicleFamilies);
}

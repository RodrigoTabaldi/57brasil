using System.Net;
using System.Net.Http.Json;
using Brasil57.Api;
using Brasil57.Domain;
using Brasil57.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Brasil57.IntegrationTests;

public sealed class CatalogFiltersTests
{
    [Fact]
    public async Task Discovery_groups_cache_expires_and_reflects_database_changes()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        var suffix = Guid.NewGuid().ToString("N");
        var category = new Category { Name = $"Antes {suffix}", Slug = $"group-{suffix}" };
        var product = new Product { Name = "Teste", Slug = $"product-{suffix}", Sku = $"57BR-{suffix}", Category = category, Brand = new Brand { Name = "Teste", Slug = $"brand-{suffix}" }, CatalogVisible = true, Inventory = new InventoryItem() };
        await using (var db = new StoreDbContext(options)) { await db.Database.MigrateAsync(); db.Products.Add(product); await db.SaveChangesAsync(); }
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-cache-{suffix}"));
        });
        using var client = factory.CreateClient();
        var firstResponse = await client.GetAsync("/api/v1/catalog-items/groups");
        var before = await firstResponse.Content.ReadAsStringAsync();
        Assert.True(firstResponse.IsSuccessStatusCode, before);
        Assert.Contains($"Antes {suffix}", before);
        await using (var db = new StoreDbContext(options)) { var item = await db.Categories.SingleAsync(x => x.Id == category.Id); item.Name = $"Depois {suffix}"; await db.SaveChangesAsync(); }
        var cached = await client.GetStringAsync("/api/v1/catalog-items/groups");
        Assert.Contains($"Antes {suffix}", cached);
        await Task.Delay(TimeSpan.FromSeconds(6));
        var refreshed = await client.GetStringAsync("/api/v1/catalog-items/groups");
        Assert.Contains($"Depois {suffix}", refreshed);
        Assert.DoesNotContain($"Antes {suffix}", refreshed);
    }

    [Fact]
    public void Vehicle_family_filter_translates_to_gin_indexable_containment()
    {
        var options = new DbContextOptionsBuilder<StoreDbContext>()
            .UseNpgsql("Host=localhost;Database=test;Username=test;Password=test").Options;
        using var db = new StoreDbContext(options);
        var sql = db.Products.Where(x => x.VehicleFamilies.Contains("moto")).ToQueryString();
        Assert.Contains("@>", sql);
    }

    [Fact]
    public async Task Catalog_falls_back_to_primary_when_replica_is_unreachable()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descart?vel.");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("ConnectionStrings:CatalogReplica", "Host=127.0.0.1;Port=1;Database=test;Username=test;Password=test;Timeout=1");
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-replica-{Guid.NewGuid():N}"));
        });
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/catalog-items?group=missing")).StatusCode);
    }

    [Fact]
    public async Task Published_products_are_filtered_and_paginated_without_drafts_or_inactive_products()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        var suffix = Guid.NewGuid().ToString("N");
        var category = new Category { Name = "Categoria teste", Slug = $"category-{suffix}" };
        var brand = new Brand { Name = "Marca teste", Slug = $"brand-{suffix}" };
        var products = Enumerable.Range(0, 27).Select(i => new Product { Name = $"Produto {suffix} {i:00}", Slug = $"product-{suffix}-{i}", Sku = $"SKU-{suffix}-{i}", Category = category, Brand = brand, Price = 10, PriceSourceReference = "Tabela verificada", Published = i != 24, Inactive = i == 25, Inventory = new InventoryItem() }).ToArray();
        await using (var db = new StoreDbContext(options)) { await db.Database.MigrateAsync(); db.Products.AddRange(products); await db.SaveChangesAsync(); }
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-pages-{suffix}"));
        });
        using var client = factory.CreateClient();
        var filter = $"q={suffix}&category={category.Slug}&brand={brand.Slug}";
        var first = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?{filter}&page=1");
        var second = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?{filter}&page=2");
        Assert.Equal(25, first!.Total);
        Assert.Equal(24, first.Items.Count);
        Assert.Equal(products[26].Id, Assert.Single(second!.Items).Id);
        var beyondLast = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?{filter}&page=3");
        Assert.Equal(25, beyondLast!.Total);
        Assert.Empty(beyondLast.Items);
        var facets = await client.GetFromJsonAsync<Facets>($"/api/v1/products/facets?{filter}");
        Assert.Equal(25, Assert.Single(facets!.Brands).Count);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/products/{products[25].Slug}")).StatusCode);
    }
    [Fact]
    public async Task Seed_classifies_products_and_catalog_filters_parent_and_subcategory()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        int expectedVolkswagen;
        int expectedArteb;
        await using (var db = new StoreDbContext(options))
        {
            await db.Database.MigrateAsync();
            await CatalogSeed.EnsureDepartmentsAsync(db);
            await CatalogSeed.EnsureProductsAsync(db);
            await CatalogSeed.EnsureProductsAsync(db);
            var product = await db.Products.Include(x => x.Category).ThenInclude(x => x.Parent).Include(x => x.Brand).SingleAsync(x => x.Sku == "57BR-011064");
            Assert.Equal("iluminacao-lanterna-traseira", product.Category.Slug);
            Assert.Equal("iluminacao", product.Category.Parent!.Slug);
            Assert.Equal("chevrolet", product.VehicleMakeSlug);
            Assert.Equal("importado", product.Brand.Slug);
            expectedVolkswagen = await db.Products.CountAsync(x => x.CatalogVisible && !x.Inactive && x.Sku.StartsWith("57BR-") && x.VehicleMakeSlug == "volkswagen" && (!x.Published || x.Price <= 0 || x.PriceSourceReference == null || x.PriceSourceReference.Trim().Length < 5));
            expectedArteb = await db.Products.CountAsync(x => x.CatalogVisible && !x.Inactive && x.Sku.StartsWith("57BR-") && x.Brand.Slug == "arteb" && (!x.Published || x.Price <= 0 || x.PriceSourceReference == null || x.PriceSourceReference.Trim().Length < 5));
        }
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-seed-{Guid.NewGuid():N}"));
        });
        using var client = factory.CreateClient();
        var parent = await client.GetFromJsonAsync<ProductPage>("/api/v1/catalog-items?group=iluminacao");
        var child = await client.GetFromJsonAsync<ProductPage>("/api/v1/catalog-items?group=iluminacao-lanterna-traseira");
        var byMake = await client.GetFromJsonAsync<ProductPage>("/api/v1/catalog-items?make=volkswagen");
        var byBrand = await client.GetFromJsonAsync<ProductPage>("/api/v1/catalog-items?brand=arteb");
        Assert.True(parent!.Total >= 621);
        Assert.Equal(621, child!.Total);
        Assert.True(expectedVolkswagen >= 168);
        Assert.Equal(expectedVolkswagen, byMake!.Total);
        Assert.True(expectedArteb >= 52);
        Assert.Equal(expectedArteb, byBrand!.Total);
    }

    [Fact]
    public async Task Catalog_vehicle_filter_requires_recorded_source_and_combines_category()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        var suffix = Guid.NewGuid().ToString("N");
        var category = new Category { Name = "Freios teste", Slug = $"freios-{suffix}" };
        var brand = new Brand { Name = "Marca teste", Slug = $"marca-{suffix}" };
        var verified = new Product { Name = "Freio confirmado", Slug = $"confirmado-{suffix}", Sku = $"57BR-{suffix}", Category = category, Brand = brand, CatalogVisible = true, VehicleFamilies = ["moto", "carro"], CompatibilitySourceReference = "Catálogo fabricante", Inventory = new InventoryItem() };
        var unverified = new Product { Name = "Freio pendente", Slug = $"pendente-{suffix}", Sku = $"57BR-P-{suffix}", Category = category, Brand = brand, CatalogVisible = true, VehicleFamilies = ["moto"], Inventory = new InventoryItem() };
        await using (var db = new StoreDbContext(options)) { await db.Database.MigrateAsync(); db.Products.AddRange(verified, unverified); await db.SaveChangesAsync(); }
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-catalog-vehicle-{suffix}"));
        });
        using var client = factory.CreateClient();
        var result = await client.GetFromJsonAsync<ProductPage>($"/api/v1/catalog-items?group={category.Slug}&vehicleType=moto");
        Assert.Equal(verified.Id, Assert.Single(result!.Items).Id);
        var byBrand = await client.GetFromJsonAsync<ProductPage>($"/api/v1/catalog-items?group={category.Slug}&brand={brand.Slug}&q={suffix}");
        Assert.Contains(byBrand!.Items, item => item.Id == verified.Id);
        Assert.Equal(0, (await client.GetFromJsonAsync<ProductPage>($"/api/v1/catalog-items?group={category.Slug}&brand=outra-marca"))!.Total);
        Assert.Equal(0, (await client.GetFromJsonAsync<ProductPage>($"/api/v1/catalog-items?group={category.Slug}&q=%25"))!.Total);
        Assert.Equal(0, (await client.GetFromJsonAsync<ProductPage>($"/api/v1/catalog-items?group={category.Slug}&q=_"))!.Total);
        Assert.Equal(0, (await client.GetFromJsonAsync<ProductPage>($"/api/v1/catalog-items?group={category.Slug}&vehicleType=caminhao"))!.Total);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/catalog-items?vehicleType=onibus")).StatusCode);
    }

    [Fact]
    public async Task Parent_category_description_and_sort_are_applied_in_database()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        var suffix = Guid.NewGuid().ToString("N");
        var parent = new Category { Name = "Freios", Slug = $"freios-{suffix}" };
        var child = new Category { Name = "Pastilhas", Slug = $"pastilhas-{suffix}", Parent = parent };
        var brand = new Brand { Name = "Marca teste", Slug = $"marca-{suffix}" };
        var products = new[] {
            new Product { Name = "Primeiro", Slug = $"primeiro-{suffix}", Sku = $"A-{suffix}", Category = child, Brand = brand, Price = 20, Published = true, PriceSourceReference = "Tabela de preços", Description = "termo exclusivo", Inventory = new InventoryItem { OnHand = 1 } },
            new Product { Name = "Segundo", Slug = $"segundo-{suffix}", Sku = $"B-{suffix}", Category = child, Brand = brand, Price = 10, Published = true, PriceSourceReference = "Tabela de preços", Description = "termo exclusivo", Inventory = new InventoryItem { OnHand = 1 } }
        };
        await using (var db = new StoreDbContext(options)) { await db.Database.MigrateAsync(); db.Products.AddRange(products); await db.SaveChangesAsync(); }
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-search-{suffix}"));
        });
        using var client = factory.CreateClient();
        var result = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?category={parent.Slug}&q=exclusivo&sort=price_asc");
        Assert.Equal(2, result!.Total);
        Assert.Equal(products[1].Id, result.Items[0].Id);
        Assert.Equal(products[0].Id, result.Items[1].Id);
        Assert.Equal(0, (await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?category={parent.Slug}&q=%25"))!.Total);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/products?sort=unknown")).StatusCode);
    }

    [Fact]
    public async Task Vehicle_family_filter_excludes_unpublished_drafts_and_handles_empty_results()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        var suffix = Guid.NewGuid().ToString("N");
        var category = new Category { Name = "Categoria de teste", Slug = $"family-test-{suffix}" };
        var brand = new Brand { Name = "Marca de teste", Slug = $"family-brand-{suffix}" };
        var families = new[] { "carro", "moto", "caminhao" };
        var products = families.Select(family => new Product
        {
            Name = $"Cadastro {family}", Slug = $"family-{family}-{suffix}", Sku = $"FAMILY-{family}-{suffix}",
            Category = category, Brand = brand, Published = false, CatalogVisible = true,
            VehicleFamilies = [family], Inventory = new InventoryItem { OnHand = 0 },
            Images = [new ProductImage { Url = $"/demo-products/{family}.png", AltText = "Imagem de referência" }]
        }).ToArray();
        await using (var setup = new StoreDbContext(options))
        {
            await setup.Database.MigrateAsync();
            setup.Products.AddRange(products);
            await setup.SaveChangesAsync();
        }

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-family-{suffix}"));
        });
        using var client = factory.CreateClient();

        foreach (var family in families)
        {
            var result = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?vehicleType={family}&category={category.Slug}");
            Assert.NotNull(result);
            Assert.Empty(result.Items);
            Assert.Equal(0, result.Total);
        }

        var noMatch = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?vehicleType=onibus&category={category.Slug}");
        Assert.NotNull(noMatch);
        Assert.Empty(noMatch.Items);
        Assert.Equal(0, noMatch.Total);
        var draftsOnly = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?vehicleType=moto&category={category.Slug}&approvedOnly=true");
        Assert.NotNull(draftsOnly);
        Assert.Empty(draftsOnly.Items);
        Assert.Equal(0, draftsOnly.Total);
    }

    [Fact]
    public async Task Vehicle_application_is_hidden_until_its_document_is_recorded()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        var suffix = Guid.NewGuid().ToString("N");
        var vehicle = new VehicleVersion { Name = "Versão teste", StartYear = 2020, EndYear = 2022,
            Model = new VehicleModel { Name = "Modelo teste", Make = new VehicleMake { Name = $"Marca teste {suffix}" } } };
        var product = new Product { Name = "Peça teste", Slug = $"application-{suffix}", Sku = $"APP-{suffix}",
            Category = new Category { Name = "Teste", Slug = $"category-{suffix}" },
            Brand = new Brand { Name = "Teste", Slug = $"brand-{suffix}" }, Price = 10m, Published = true,
            PriceSourceReference = "Tabela preço 4", StockSourceReference = "Nota fiscal 123",
            Inventory = new InventoryItem { OnHand = 1 } };
        await using (var setup = new StoreDbContext(options))
        {
            await setup.Database.MigrateAsync();
            setup.Products.Add(product);
            setup.ProductApplications.Add(new ProductApplication { Product = product, VehicleVersion = vehicle, StartYear = 2020, EndYear = 2022 });
            await setup.SaveChangesAsync();
        }
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-application-{suffix}"));
        });
        using var client = factory.CreateClient();
        Assert.Empty((await client.GetFromJsonAsync<List<object>>($"/api/v1/products/{product.Slug}/applications"))!);
        Assert.Equal(0, (await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?vehicleVersion={vehicle.Id}&category={product.Category.Slug}"))!.Total);

        await using (var db = new StoreDbContext(options))
            await db.Products.Where(x => x.Id == product.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.CompatibilitySourceReference, "Catálogo fabricante 5"));
        Assert.Single((await client.GetFromJsonAsync<List<object>>($"/api/v1/products/{product.Slug}/applications"))!);
        Assert.Equal(1, (await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?vehicleVersion={vehicle.Id}&category={product.Category.Slug}"))!.Total);
    }

    [Fact]
    public async Task Price_and_facets_ignore_own_stock_and_use_the_same_database_filters()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        var category = new Category { Name = "Teste", Slug = $"teste-{Guid.NewGuid():N}" };
        var brand = new Brand { Name = "Teste", Slug = $"teste-{Guid.NewGuid():N}" };
        var available = new Product { Name = "Peça disponível", Slug = $"teste-{Guid.NewGuid():N}", Sku = $"TEST-{Guid.NewGuid():N}", Category = category, Brand = brand, Price = 10m, PriceSourceReference = "Tabela de preços", Published = true, Inventory = new InventoryItem { OnHand = 1 } };
        var unavailable = new Product { Name = "Peça sem estoque próprio", Slug = $"teste-{Guid.NewGuid():N}", Sku = $"TEST-{Guid.NewGuid():N}", Category = category, Brand = brand, Price = 20m, PriceSourceReference = "Tabela de preços", Published = true, Inventory = new InventoryItem { OnHand = 0 } };
        var draft = new Product { Name = "Peça em cadastro", Slug = $"teste-{Guid.NewGuid():N}", Sku = $"TEST-{Guid.NewGuid():N}", Category = category, Brand = brand, Price = 25m, CatalogVisible = true, Inventory = new InventoryItem { OnHand = 0 } };
        await using (var setup = new StoreDbContext(options))
        {
            await setup.Database.MigrateAsync();
            setup.Products.AddRange(available, unavailable, draft);
            await setup.SaveChangesAsync();
        }
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), "brasil57-catalog-test-keys"));
        });
        using var client = factory.CreateClient();
        var query = $"category={category.Slug}&minPrice=0&maxPrice=15&availableOnly=true";
        var products = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?{query}");
        Assert.NotNull(products);
        Assert.Equal(1, products.Total);
        Assert.Equal(available.Id, Assert.Single(products.Items).Id);
        var facets = await client.GetFromJsonAsync<Facets>($"/api/v1/products/facets?{query}");
        Assert.NotNull(facets);
        Assert.Equal(category.Slug, Assert.Single(facets.Categories).Slug);
        Assert.Equal(1, Assert.Single(facets.Brands).Count);
        Assert.Equal(2, (await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?category={category.Slug}"))!.Total);
        Assert.Equal(2, (await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?category={category.Slug}&approvedOnly=true"))!.Total);
        Assert.Equal(2, (await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?category={category.Slug}&approvedOnly=false"))!.Total);
        var approvedFacets = await client.GetFromJsonAsync<Facets>($"/api/v1/products/facets?category={category.Slug}&approvedOnly=true");
        Assert.Equal(2, Assert.Single(approvedFacets!.Categories).Count);
        Assert.Equal(2, Assert.Single(approvedFacets.Brands).Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/products?minPrice=20&maxPrice=10")).StatusCode);
    }

    [Fact]
    public async Task Illustrative_vehicle_family_filter_excludes_unpublished_drafts_and_handles_empty_results()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        var suffix = Guid.NewGuid().ToString("N");
        var category = new Category { Name = "Teste ilustrativo", Slug = $"demo-{suffix}" };
        var brand = new Brand { Name = "Marca pendente", Slug = $"demo-{suffix}" };
        var products = new[]
        {
            new Product { Name = "Peça carro", Slug = $"demo-carro-{suffix}", Sku = $"DEMO-CAR-{suffix}", Category = category, Brand = brand, CatalogVisible = true, VehicleFamilies = ["carro"], Inventory = new InventoryItem { OnHand = 0 } },
            new Product { Name = "Peça moto", Slug = $"demo-moto-{suffix}", Sku = $"DEMO-MOTO-{suffix}", Category = category, Brand = brand, CatalogVisible = true, VehicleFamilies = ["moto"], Inventory = new InventoryItem { OnHand = 0 } },
            new Product { Name = "Peça caminhão", Slug = $"demo-caminhao-{suffix}", Sku = $"DEMO-TRUCK-{suffix}", Category = category, Brand = brand, CatalogVisible = true, VehicleFamilies = ["caminhao"], Inventory = new InventoryItem { OnHand = 0 } },
        };
        await using (var setup = new StoreDbContext(options))
        {
            await setup.Database.MigrateAsync();
            setup.Products.AddRange(products);
            var motorcycleCategory = await setup.Categories.SingleOrDefaultAsync(x => x.Slug == "motocicletas");
            if (motorcycleCategory is null)
            {
                motorcycleCategory = new Category { Name = "Motocicletas", Slug = "motocicletas" };
                setup.Categories.Add(motorcycleCategory);
            }
            setup.Products.Add(new Product
            {
                Name = "Categoria antiga sem família",
                Slug = $"demo-legacy-moto-{suffix}",
                Sku = $"DEMO-LEGACY-{suffix}",
                Category = motorcycleCategory,
                Brand = brand,
                CatalogVisible = true,
                Inventory = new InventoryItem { OnHand = 0 }
            });
            await setup.SaveChangesAsync();
        }
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-demo-family-{suffix}"));
        });
        using var client = factory.CreateClient();

        foreach (var family in new[] { "carro", "moto", "caminhao" })
        {
            var result = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?vehicleType={family}&brand={brand.Slug}");
            Assert.NotNull(result);
            Assert.Empty(result.Items);
            Assert.Equal(0, result.Total);
        }

        var empty = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?vehicleType=moto&q=sem-correspondencia-{suffix}");
        Assert.NotNull(empty);
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.Total);
    }

    [Fact]
    public async Task Trigram_and_catalog_query_indexes_exist_and_text_search_matches_catalog_and_products()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var category = new Category { Name = $"Iluminação {suffix}", Slug = $"ilum-{suffix}" };
        var brand = new Brand { Name = $"MarcaTrgm {suffix}", Slug = $"marca-trgm-{suffix}" };
        var discoveryProduct = new Product
        {
            Name = $"Lanterna Traseira Lado Direito {suffix}",
            Slug = $"lanterna-dir-{suffix}",
            Sku = $"57BR-TRGM-{suffix}",
            ManufacturerCode = $"OEM-{suffix}",
            Category = category,
            Brand = brand,
            CatalogVisible = true,
            Inventory = new InventoryItem()
        };
        var purchasableProduct = new Product
        {
            Name = $"Farol Auxiliar {suffix}",
            Slug = $"farol-aux-{suffix}",
            Sku = $"PUB-TRGM-{suffix}",
            Category = category,
            Brand = brand,
            Price = 149.90m,
            PriceSourceReference = "Tabela verificada",
            Published = true,
            WeightKg = 1.2m,
            HeightCm = 10,
            WidthCm = 15,
            LengthCm = 20,
            Inventory = new InventoryItem { OnHand = 3 }
        };

        await using (var db = new StoreDbContext(options))
        {
            await db.Database.MigrateAsync();
            var hasTrgm = await db.Database.SqlQueryRaw<int>("SELECT 1 AS \"Value\" FROM pg_extension WHERE extname = 'pg_trgm'").AnyAsync();
            Assert.True(hasTrgm);

            var indexes = await db.Database.SqlQueryRaw<string>(
                "SELECT indexname AS \"Value\" FROM pg_indexes WHERE schemaname = 'public' AND indexname IN ('IX_Products_Name_Trgm', 'IX_Products_SearchVector_Pt', 'IX_PartTypes_SearchVector_Pt', 'IX_Products_CatalogDiscovery_OrderName', 'IX_Products_Purchasable_OrderName', 'IX_ProductApplications_Version_Years_Product')")
                .ToListAsync();
            Assert.Equal(6, indexes.Count);

            db.Products.AddRange(discoveryProduct, purchasableProduct);
            await db.SaveChangesAsync();
        }

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-trgm-{suffix}"));
        });
        using var client = factory.CreateClient();

        var catalogByCode = await client.GetFromJsonAsync<ProductPage>($"/api/v1/catalog-items?q=OEM-{suffix}&side=direito");
        Assert.NotNull(catalogByCode);
        Assert.Equal(1, catalogByCode.Total);
        Assert.Equal(discoveryProduct.Id, Assert.Single(catalogByCode.Items).Id);

        var catalogStemmed = await client.GetFromJsonAsync<ProductPage>($"/api/v1/catalog-items?q=Lanternas {suffix}");
        Assert.NotNull(catalogStemmed);
        Assert.Equal(1, catalogStemmed.Total);
        Assert.Equal(discoveryProduct.Id, Assert.Single(catalogStemmed.Items).Id);

        var productsByName = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?q=Auxiliar {suffix}");
        Assert.NotNull(productsByName);
        Assert.Equal(1, productsByName.Total);
        Assert.Equal(purchasableProduct.Id, Assert.Single(productsByName.Items).Id);
    }

    [Fact]
    public async Task Vehicle_version_and_year_filter_uses_product_applications_without_year_null_or()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var category = new Category { Name = $"Freio {suffix}", Slug = $"freio-{suffix}" };
        var brand = new Brand { Name = $"MarcaApp {suffix}", Slug = $"marca-app-{suffix}" };
        var make = new VehicleMake { Name = $"Montadora {suffix}" };
        var model = new VehicleModel { Make = make, Name = $"Modelo {suffix}" };
        var version = new VehicleVersion { Model = model, Name = $"1.0 {suffix}", StartYear = 2015, EndYear = 2022 };
        var product = new Product
        {
            Name = $"Pastilha {suffix}",
            Slug = $"pastilha-{suffix}",
            Sku = $"APP-{suffix}",
            Category = category,
            Brand = brand,
            Price = 99.90m,
            PriceSourceReference = "Tabela verificada",
            CompatibilitySourceReference = "Catálogo fabricante",
            Published = true,
            WeightKg = 1m,
            HeightCm = 5,
            WidthCm = 10,
            LengthCm = 15,
            Inventory = new InventoryItem { OnHand = 2 }
        };
        var application = new ProductApplication
        {
            Product = product,
            VehicleVersion = version,
            StartYear = 2016,
            EndYear = 2020
        };

        await using (var db = new StoreDbContext(options))
        {
            await db.Database.MigrateAsync();
            db.VehicleMakes.Add(make);
            db.VehicleModels.Add(model);
            db.VehicleVersions.Add(version);
            db.Products.Add(product);
            db.ProductApplications.Add(application);
            await db.SaveChangesAsync();
        }

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-app-{suffix}"));
        });
        using var client = factory.CreateClient();

        var matchWithoutYear = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?vehicleVersion={version.Id}");
        Assert.Equal(1, matchWithoutYear!.Total);
        Assert.Equal(product.Id, Assert.Single(matchWithoutYear.Items).Id);

        var matchInYear = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?vehicleVersion={version.Id}&year=2018");
        Assert.Equal(1, matchInYear!.Total);

        var outOfYear = await client.GetFromJsonAsync<ProductPage>($"/api/v1/products?vehicleVersion={version.Id}&year=2023");
        Assert.Equal(0, outOfYear!.Total);
    }

    [Fact]
    public async Task Catalog_items_supports_keyset_cursor_pagination()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(connection).Options;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var category = new Category { Name = $"Suspensão {suffix}", Slug = $"susp-{suffix}" };
        var brand = new Brand { Name = $"MarcaCur {suffix}", Slug = $"marca-cur-{suffix}" };
        var products = Enumerable.Range(0, 26).Select(i => new Product
        {
            Name = $"Amortecedor {suffix} {i:00}",
            Slug = $"amortecedor-{suffix}-{i}",
            Sku = $"57BR-CUR-{suffix}-{i:00}",
            Category = category,
            Brand = brand,
            CatalogVisible = true,
            Inventory = new InventoryItem()
        }).ToArray();

        await using (var db = new StoreDbContext(options))
        {
            await db.Database.MigrateAsync();
            db.Products.AddRange(products);
            await db.SaveChangesAsync();
        }

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-cur-{suffix}"));
        });
        using var client = factory.CreateClient();

        var first = await client.GetFromJsonAsync<CursorPage>($"/api/v1/catalog-items?brand={brand.Slug}");
        Assert.NotNull(first);
        Assert.Equal(26, first.Total);
        Assert.Equal(24, first.Items.Count);
        Assert.False(string.IsNullOrWhiteSpace(first.NextCursor));

        var second = await client.GetFromJsonAsync<CursorPage>($"/api/v1/catalog-items?brand={brand.Slug}&cursor={Uri.EscapeDataString(first.NextCursor!)}");
        Assert.NotNull(second);
        Assert.Equal(2, second.Items.Count);
        Assert.Null(second.NextCursor);
    }

    private sealed record CursorPage(List<ProductItem> Items, int Total, string? NextCursor);
    private sealed record ProductPage(List<ProductItem> Items, int Total);
    private sealed record ProductItem(Guid Id, string? ImageUrl);
    private sealed record Facets(List<Facet> Categories, List<Facet> Brands);
    private sealed record Facet(string Slug, int Count);
}

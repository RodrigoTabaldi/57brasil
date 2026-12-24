using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Brasil57.Domain;
using Brasil57.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Brasil57.IntegrationTests;

public sealed class AdminProductPublishingTests
{
    [Fact]
    public async Task Published_product_cannot_be_created_with_placeholder_brand_or_made_incomplete()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        var adminEmail = $"admin-{Guid.NewGuid():N}@example.test";
        var otherEmail = $"other-{Guid.NewGuid():N}@example.test";
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.ConfigureServices(services => services.AddSingleton(new Brasil57.Api.AdminOwner(adminEmail)));
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-admin-{Guid.NewGuid():N}"));
        });
        Guid categoryId, placeholderBrandId, realBrandId;

        var customerEmail = $"customer-{Guid.NewGuid():N}@example.test";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            await db.Database.MigrateAsync();
            var suffix = Guid.NewGuid().ToString("N");
            var category = new Category { Name = "Teste", Slug = $"category-{suffix}" };
            var placeholder = new Brand { Name = "A confirmar", Slug = "marca-a-confirmar" };
            var real = new Brand { Name = "Marca real", Slug = $"brand-{suffix}" };
            // The shared disposable database may already contain the catalog placeholder.
            placeholderBrandId = await db.Brands.Where(x => x.Slug == placeholder.Slug).Select(x => x.Id).FirstOrDefaultAsync();
            if (placeholderBrandId == Guid.Empty) { db.Brands.Add(placeholder); placeholderBrandId = placeholder.Id; }
            db.Categories.Add(category); db.Brands.Add(real);
            await db.SaveChangesAsync();
            categoryId = category.Id; realBrandId = real.Id;

            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            if (!await roles.RoleExistsAsync("Administrator")) Assert.True((await roles.CreateAsync(new IdentityRole<Guid>("Administrator"))).Succeeded);
            var users = scope.ServiceProvider.GetRequiredService<UserManager<StoreUser>>();
            var other = new StoreUser { UserName = otherEmail, Email = otherEmail, FullName = "Outro" };
            Assert.True((await users.CreateAsync(other, "StrongPassword1!")).Succeeded);
            Assert.True((await users.AddToRoleAsync(other, "Administrator")).Succeeded);
            var admin = new StoreUser { UserName = adminEmail, Email = adminEmail, FullName = "Admin Teste" };
            Assert.True((await users.CreateAsync(admin, "StrongPassword1!")).Succeeded);
            Assert.True((await users.AddToRoleAsync(admin, "Administrator")).Succeeded);
            Assert.True((await users.CreateAsync(new StoreUser { UserName = customerEmail, Email = customerEmail, FullName = "Cliente Teste" }, "StrongPassword1!")).Succeeded);
        }

        using (var other = factory.CreateClient())
        {
            var credentials = new { email = otherEmail, password = "StrongPassword1!" };
            Assert.Equal(HttpStatusCode.Unauthorized, (await Send(other, HttpMethod.Post, "/api/v1/admin/session", credentials)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Send(other, HttpMethod.Post, "/api/v1/account/login", credentials)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/v1/admin/identity")).StatusCode);
        }
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/admin/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/v1/admin/session", new { email = adminEmail, password = "StrongPassword1!" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/orders")).StatusCode);
        await using (var setupScope = factory.Services.CreateAsyncScope())
        {
            var users = setupScope.ServiceProvider.GetRequiredService<UserManager<StoreUser>>();
            var user = (await users.FindByEmailAsync(adminEmail))!;
            var code = AuthenticatorCode((await users.GetAuthenticatorKeyAsync(user))!);
            Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/v1/admin/mfa/setup", new { code })).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Delete, "/api/v1/admin/session", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/admin/orders")).StatusCode);
        await using (var loginScope = factory.Services.CreateAsyncScope())
        {
            var users = loginScope.ServiceProvider.GetRequiredService<UserManager<StoreUser>>();
            var user = (await users.FindByEmailAsync(adminEmail))!;
            var code = AuthenticatorCode((await users.GetAuthenticatorKeyAsync(user))!);
            Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Post, "/api/v1/admin/session", new { email = adminEmail, password = "StrongPassword1!", code })).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Post, "/api/v1/visits", new { })).StatusCode);
        using (var overview = await client.GetAsync("/api/v1/admin/overview"))
        {
            Assert.Equal(HttpStatusCode.OK, overview.StatusCode);
            using var json = System.Text.Json.JsonDocument.Parse(await overview.Content.ReadAsStringAsync());
            Assert.True(json.RootElement.GetProperty("visitsToday").GetInt64() >= 1);
        }
        var orderSearch = $"pedido-{Guid.NewGuid():N}@example.test";
        Guid historicalOrderId;
        await using (var orderScope = factory.Services.CreateAsyncScope())
        {
            var db = orderScope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var seeded = Enumerable.Range(0, 27).Select(i => new Order {
                CartId = Guid.NewGuid(), IdempotencyKey = Guid.NewGuid().ToString("N"), RequestHash = new string('A', 64),
                BuyerEmail = orderSearch, BuyerName = "Nome hist?rico", BuyerPhone = "65999999999", ShippingAddress = "Endere?o hist?rico",
                Status = i == 0 ? OrderStatus.Cancelled : OrderStatus.AwaitingPayment, ItemsTotal = 20m,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-i)
            }).ToArray();
            historicalOrderId = seeded[0].Id;
            db.Orders.AddRange(seeded);
            await db.SaveChangesAsync();
        }
        using (var ordersPage = await client.GetAsync($"/api/v1/admin/orders?q={orderSearch}&status=pending&page=2"))
        {
            Assert.Equal(HttpStatusCode.OK, ordersPage.StatusCode);
            using var json = System.Text.Json.JsonDocument.Parse(await ordersPage.Content.ReadAsStringAsync());
            Assert.Equal(26, json.RootElement.GetProperty("total").GetInt32());
            Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        }
        using (var historical = await client.GetAsync($"/api/v1/admin/orders?q={historicalOrderId}&status=cancelled"))
        {
            using var json = System.Text.Json.JsonDocument.Parse(await historical.Content.ReadAsStringAsync());
            var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal("Nome hist?rico", item.GetProperty("buyerName").GetString());
            Assert.Equal("Endere?o hist?rico", item.GetProperty("shippingAddress").GetString());
        }
        var supplierPath = $"/api/v1/admin/orders/{historicalOrderId}/supplier-confirmation";
        Assert.Equal(HttpStatusCode.Conflict, (await Send(client, HttpMethod.Post, supplierPath, new { status = "Confirmed", details = "Fornecedor, protocolo 123" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Post, supplierPath, new { status = "Pending", details = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Post, supplierPath, new { status = "Pending", details = "Contato iniciado" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Post, supplierPath, new { status = "Unavailable", details = "SKU-1 indispon?vel; protocolo 123" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(client, HttpMethod.Post, supplierPath, new { status = "Confirmed", details = "Sem nova consulta" })).StatusCode);
        using (var operational = await client.GetAsync($"/api/v1/admin/orders?q={historicalOrderId}&supplierStatus=Unavailable"))
        {
            using var json = System.Text.Json.JsonDocument.Parse(await operational.Content.ReadAsStringAsync());
            var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal("cancelled", item.GetProperty("status").GetString());
            Assert.Equal("Unavailable", item.GetProperty("supplierStatus").GetString());
            Assert.Equal(2, item.GetProperty("supplierEvents").GetArrayLength());
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/admin/orders?status=shipped")).StatusCode);
        var pageSuffix = Guid.NewGuid().ToString("N");
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<StoreDbContext>();
            for (var i = 0; i < 101; i++) db.Products.Add(new Product { Name = $"Pagination {pageSuffix} {i:000}", Slug = $"pagination-{pageSuffix}-{i}", Sku = $"PAGE-{pageSuffix}-{i}", CategoryId = categoryId, BrandId = realBrandId, Inventory = new InventoryItem { OnHand = 0 } });
            await db.SaveChangesAsync();
        }
        using (var page = await client.GetAsync($"/api/v1/admin/products?q=Pagination%20{pageSuffix}&page=2"))
        {
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            using var json = System.Text.Json.JsonDocument.Parse(await page.Content.ReadAsStringAsync());
            Assert.Equal(101, json.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(50, json.RootElement.GetProperty("items").GetArrayLength());
        }
        using (var customer = factory.CreateClient())
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await customer.GetAsync("/api/v1/admin/accounts")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Send(customer, HttpMethod.Post, "/api/v1/account/login", new { email = adminEmail, password = "StrongPassword1!" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/v1/admin/accounts")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/v1/admin/orders")).StatusCode);
        }
        var draftSku = $"DRAFT-{Guid.NewGuid():N}";
        var draftInput = new { name = "Produto de teste", slug = draftSku.ToLowerInvariant(), sku = draftSku, categoryId, brandId = realBrandId, price = 10m, stock = 0, published = false, priceSourceReference = "Tabela verificada 123", weightKg = 1m, heightCm = 1m, widthCm = 1m, lengthCm = 1m };
        using (var customer = factory.CreateClient()) {
            Assert.Equal(HttpStatusCode.OK, (await Send(customer, HttpMethod.Post, "/api/v1/account/login", new { email = customerEmail, password = "StrongPassword1!" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(customer, HttpMethod.Post, "/api/v1/admin/products", draftInput)).StatusCode);
        }
        var createdDraft = await Send(client, HttpMethod.Post, "/api/v1/admin/products", draftInput);
        Assert.Equal(HttpStatusCode.Created, createdDraft.StatusCode);
        var draftBody = await createdDraft.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var draftId = draftBody.GetProperty("id").GetGuid();
        var draftPath = $"/api/v1/admin/products/{draftId}";
        var priceId = draftBody.GetProperty("priceId").GetGuid();
        Assert.NotEqual(Guid.Empty, priceId);
        using (var listed = System.Text.Json.JsonDocument.Parse(await client.GetStringAsync($"/api/v1/admin/products?q={draftSku}"))) {
            var item = Assert.Single(listed.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(priceId, item.GetProperty("priceId").GetGuid());
        }
        var emptySku = $"EMPTY-{Guid.NewGuid():N}";
        using var emptyProduct = await Send(client, HttpMethod.Post, "/api/v1/admin/products", new { name = "Produto sem preço", slug = emptySku.ToLowerInvariant(), sku = emptySku, categoryId, brandId = realBrandId, price = 0m, stock = 0, published = false });
        Assert.Equal(HttpStatusCode.Created, emptyProduct.StatusCode);
        var emptyBody = await emptyProduct.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var emptyProductId = emptyBody.GetProperty("id").GetGuid();
        var emptyPriceId = emptyBody.GetProperty("priceId").GetGuid();
        Assert.NotEqual(Guid.Empty, emptyPriceId); Assert.NotEqual(priceId, emptyPriceId);
        await using (var emptyScope = factory.Services.CreateAsyncScope()) {
            var saved = await emptyScope.ServiceProvider.GetRequiredService<StoreDbContext>().Products.SingleAsync(x => x.Id == emptyProductId);
            Assert.Equal(0m, saved.Price); Assert.Null(saved.PriceSourceReference); Assert.False(saved.Published); Assert.Equal(emptyPriceId, saved.PriceId);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Post, "/api/v1/admin/products", new { name = "Preço inválido", slug = $"invalid-{Guid.NewGuid():N}", sku = $"INVALID-{Guid.NewGuid():N}", categoryId, brandId = realBrandId, price = 1.001m, stock = 0, published = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Patch, draftPath, new { price = 10.999m, priceSourceReference = "Tabela verificada 123" })).StatusCode);
        await using (var priceScope = factory.Services.CreateAsyncScope()) {
            var savedPrice = await priceScope.ServiceProvider.GetRequiredService<StoreDbContext>().Products.Where(x => x.Id == draftId).Select(x => new { x.Price, x.PriceId }).SingleAsync();
            Assert.Equal(10m, savedPrice.Price); Assert.Equal(priceId, savedPrice.PriceId);
        }
        using (var draftCatalog = await client.GetAsync($"/api/v1/catalog-items?q={draftSku}")) {
            Assert.Equal(HttpStatusCode.OK, draftCatalog.StatusCode);
            using var json = System.Text.Json.JsonDocument.Parse(await draftCatalog.Content.ReadAsStringAsync());
            Assert.Empty(json.RootElement.GetProperty("items").EnumerateArray());
        }
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/catalog-items/{draftSku.ToLowerInvariant()}")).StatusCode);
        using (var customer = factory.CreateClient()) {
            Assert.Equal(HttpStatusCode.OK, (await Send(customer, HttpMethod.Post, "/api/v1/account/login", new { email = customerEmail, password = "StrongPassword1!" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(customer, HttpMethod.Patch, draftPath, new { published = true })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(customer, HttpMethod.Post, $"{draftPath}/images", new { url = "https://example.test/image.jpg", altText = "Imagem", sortOrder = 0 })).StatusCode);
        }
        var newSlug = $"edited-{Guid.NewGuid():N}";
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Patch, draftPath, new { name = "Produto editado", slug = newSlug, description = "Especifica??es t?cnicas" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Patch, draftPath, new { applicationNotes = "Aplica??o sem fonte" })).StatusCode);
        var firstImage = await Send(client, HttpMethod.Post, $"{draftPath}/images", new { url = "https://example.test/first.jpg", altText = "Primeira", sortOrder = 0 });
        var secondImage = await Send(client, HttpMethod.Post, $"{draftPath}/images", new { url = "https://example.test/second.jpg", altText = "Segunda", sortOrder = 1 });
        Assert.Equal(HttpStatusCode.Created, firstImage.StatusCode); Assert.Equal(HttpStatusCode.Created, secondImage.StatusCode);
        var firstId = (await firstImage.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetGuid();
        var secondId = (await secondImage.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Put, $"{draftPath}/images/order", new { imageIds = new[] { firstId, firstId } })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Put, $"{draftPath}/images/order", new { imageIds = new[] { secondId, firstId } })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Patch, draftPath, new { published = true })).StatusCode);
        using (var published = await client.GetAsync($"/api/v1/products/{newSlug}")) { Assert.Equal(HttpStatusCode.OK, published.StatusCode); Assert.True((await published.Content.ReadAsStringAsync()).IndexOf("second.jpg") < (await published.Content.ReadAsStringAsync()).IndexOf("first.jpg")); }
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Delete, $"{draftPath}/images/{firstId}", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Patch, draftPath, new { published = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/products/{newSlug}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/catalog-items/{newSlug}")).StatusCode);
        var sku = $"PUBLISH-{Guid.NewGuid():N}";
        object Input(Guid brandId) => new { name = "Peça verificada", slug = sku.ToLowerInvariant(), sku, categoryId, brandId,
            price = 10m, stock = 1, published = true, weightKg = 1m, heightCm = 1m, widthCm = 1m, lengthCm = 1m,
            priceSourceReference = "Tabela de preços 4", stockSourceReference = "Nota fiscal 123" };
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Post, "/api/v1/admin/products", Input(placeholderBrandId))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Send(client, HttpMethod.Post, "/api/v1/admin/products", Input(realBrandId))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(client, HttpMethod.Post, "/api/v1/admin/products", Input(realBrandId))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(client, HttpMethod.Post, "/api/v1/admin/products", new { name = "Duplicado", slug = $"other-{Guid.NewGuid():N}", sku = sku.ToLowerInvariant(), categoryId, brandId = realBrandId, price = 0m, stock = 0, published = false })).StatusCode);

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<StoreDbContext>();
        var product = await verifyDb.Products.AsNoTracking().SingleAsync(x => x.Sku == sku);
        var path = $"/api/v1/admin/products/{product.Id}";
        using (var listing = await client.GetAsync($"/api/v1/products?q={sku}"))
        {
            Assert.True(listing.Headers.CacheControl?.NoStore);
            using var json = System.Text.Json.JsonDocument.Parse(await listing.Content.ReadAsStringAsync());
            Assert.Equal(1, json.RootElement.GetProperty("total").GetInt32());
        }
        Assert.Equal(HttpStatusCode.Created, (await Send(client, HttpMethod.Post, $"{path}/images", new { url = "https://example.test/foto.jpg", altText = "Foto da peça", sortOrder = 0 })).StatusCode);
        using (var catalog = await client.GetAsync($"/api/v1/products/{product.Slug}"))
        {
            Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
            Assert.Contains("https://example.test/foto.jpg", await catalog.Content.ReadAsStringAsync());
        }
        var order = new Order { CartId = Guid.NewGuid(), IdempotencyKey = Guid.NewGuid().ToString("N"), RequestHash = new string('A', 64), BuyerEmail = "comprador@example.test", ShippingAddress = "Rua A, 123", Status = OrderStatus.Paid, PaidAt = DateTimeOffset.UtcNow, ItemsTotal = 10m, Items = [new OrderItem { ProductId = product.Id, Sku = product.Sku, Name = product.Name, Quantity = 1, UnitPrice = 10m }] };
        verifyDb.Orders.Add(order);
        var pendingOrder = new Order { CartId = Guid.NewGuid(), IdempotencyKey = Guid.NewGuid().ToString("N"), RequestHash = new string('B', 64), BuyerEmail = "pendente@example.test", BuyerName = "Nome histórico", BuyerPhone = "11999999999", ShippingCep = "01001000", ShippingStreet = "Rua B", ShippingNumber = "15", ShippingNeighborhood = "Centro", ShippingCity = "São Paulo", ShippingState = "SP", ItemsTotal = 10m, Items = [new OrderItem { ProductId = product.Id, Sku = product.Sku, Name = product.Name, Quantity = 1, UnitPrice = 10m }] };
        verifyDb.Orders.Add(pendingOrder);
        await verifyDb.SaveChangesAsync();
        using (var pending = await client.GetAsync("/api/v1/admin/orders?status=pending"))
        {
            Assert.Equal(HttpStatusCode.OK, pending.StatusCode);
            var content = await pending.Content.ReadAsStringAsync();
            Assert.Contains("pendente@example.test", content);
            Assert.Contains("Rua B", content);
            Assert.Contains("11999999999", content);
            Assert.DoesNotContain("comprador@example.test", content);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Patch, path, new { price = 0m })).StatusCode);
        Assert.Equal(10m, await verifyDb.Products.Where(x => x.Id == product.Id).Select(x => x.Price).SingleAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Patch, path, new { price = 12m })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Patch, path, new { price = 12m, priceSourceReference = "Tabela de preços 5" })).StatusCode);
        Assert.Equal(12m, await verifyDb.Products.Where(x => x.Id == product.Id).Select(x => x.Price).SingleAsync());
        Assert.True(await verifyDb.AuditLogs.AsNoTracking().AnyAsync(x => x.EntityId == product.Id && x.Action == "update_price"));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Post, $"/api/v1/admin/inventory/{product.Id}/adjustments", new { delta = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Post, $"/api/v1/admin/inventory/{product.Id}/adjustments", new { delta = 1, sourceReference = "Nota fiscal 124" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Post, $"/api/v1/admin/inventory/{product.Id}/adjustments", new { delta = 1, sourceReference = "Nota fiscal 124", reason = "Recebimento de mercadoria" })).StatusCode);
        Assert.Contains("Nota fiscal 124", (await verifyDb.AuditLogs.AsNoTracking().Where(x => x.EntityId == product.Id && x.Action.StartsWith("stock_adjust_")).OrderByDescending(x => x.CreatedAt).Select(x => x.EvidenceSnapshot).FirstAsync())!);
        Assert.Contains("Recebimento de mercadoria", (await verifyDb.AuditLogs.AsNoTracking().Where(x => x.EntityId == product.Id && x.Action.StartsWith("stock_adjust_")).OrderByDescending(x => x.CreatedAt).Select(x => x.EvidenceSnapshot).FirstAsync())!);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Patch, path, new { price = 0m, published = false })).StatusCode);
        Assert.False(await verifyDb.Products.Where(x => x.Id == product.Id).Select(x => x.Published).SingleAsync());
        Assert.True(await verifyDb.Products.Where(x => x.Id == product.Id).Select(x => x.Inactive).SingleAsync());
        using (var inactive = await client.GetAsync($"/api/v1/admin/products?status=inactive&q={sku}"))
        {
            Assert.Equal(HttpStatusCode.OK, inactive.StatusCode);
            using var json = System.Text.Json.JsonDocument.Parse(await inactive.Content.ReadAsStringAsync());
            Assert.Equal(1, json.RootElement.GetProperty("total").GetInt32());
        }
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/products/{product.Slug}")).StatusCode);
        using (var listing = await client.GetAsync($"/api/v1/products?q={sku}"))
        {
            using var json = System.Text.Json.JsonDocument.Parse(await listing.Content.ReadAsStringAsync());
            Assert.Equal(0, json.RootElement.GetProperty("total").GetInt32());
        }
        using (var facets = await client.GetAsync($"/api/v1/products/facets?q={sku}"))
        {
            using var json = System.Text.Json.JsonDocument.Parse(await facets.Content.ReadAsStringAsync());
            Assert.Empty(json.RootElement.GetProperty("brands").EnumerateArray());
        }
        using (var orders = await client.GetAsync("/api/v1/admin/orders?status=paid"))
        {
            Assert.Equal(HttpStatusCode.OK, orders.StatusCode);
            var content = await orders.Content.ReadAsStringAsync();
            Assert.Contains("comprador@example.test", content);
            Assert.Contains("Rua A, 123", content);
            Assert.Contains(product.Sku, content);
        }
        Assert.True(await verifyDb.AuditLogs.AsNoTracking().AnyAsync(x => x.EntityId == product.Id && x.Action == "update_status"));
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, object body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Origin", "http://localhost");
        return await client.SendAsync(request);
    }
    private static string AuthenticatorCode(string key)
    {
        var bytes = new List<byte>(); var buffer = 0; var bits = 0;
        foreach (var character in key.TrimEnd('=')) {
            var value = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(char.ToUpperInvariant(character));
            if (value < 0) continue;
            buffer = (buffer << 5) | value; bits += 5;
            if (bits >= 8) { bits -= 8; bytes.Add((byte)(buffer >> bits)); }
        }
        var counter = BitConverter.GetBytes(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        if (BitConverter.IsLittleEndian) Array.Reverse(counter);
        var hash = HMACSHA1.HashData(bytes.ToArray(), counter);
        var offset = hash[^1] & 15;
        var number = ((hash[offset] & 127) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (number % 1000000).ToString("D6");
    }
}

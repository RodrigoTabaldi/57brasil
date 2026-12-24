using System.Net;
using System.Net.Http.Json;
using Brasil57.Domain;
using Brasil57.Application;
using Brasil57.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Brasil57.IntegrationTests;

public sealed class ProductPurchaseRequestTests
{
    private sealed class Shipping : IShippingProvider
    {
        public Task<IReadOnlyList<ShippingOption>> QuoteAsync(string cep, IReadOnlyList<ShippingProduct> products, CancellationToken ct) => Task.FromResult<IReadOnlyList<ShippingOption>>([new("1", "Entrega", 10m, 2)]);
    }

    [Fact]
    public async Task Public_unpriced_items_can_be_saved_without_a_price_but_cannot_be_checked_out()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE") ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseEnvironment("Testing"); builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-unpriced-{Guid.NewGuid():N}"));
            builder.ConfigureServices(services => {
                services.AddSingleton<IShippingProvider, Shipping>();
                services.ConfigureApplicationCookie(options => options.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.SameAsRequest);
            });
        });
        var suffix = Guid.NewGuid().ToString("N");
        var category = new Category { Name = "Teste", Slug = $"cat-{suffix}" };
        var brand = new Brand { Name = "Teste", Slug = $"brand-{suffix}" };
        var product = new Product { Name = "Peça sob consulta", Slug = $"peca-{suffix}", Sku = $"57BR-{suffix}", Category = category, Brand = brand, CatalogVisible = true, Inventory = new InventoryItem() };
        var hidden = new Product { Name = "Rascunho", Slug = $"hidden-{suffix}", Sku = $"HIDDEN-{suffix}", Category = category, Brand = brand, Inventory = new InventoryItem() };
        await using (var scope = factory.Services.CreateAsyncScope()) { var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>(); await db.Database.MigrateAsync(); db.Products.AddRange(product, hidden); await db.SaveChangesAsync(); }
        using var client = factory.CreateClient();
        async Task<HttpResponseMessage> Send(HttpMethod method, string path, object body, string? key = null) {
            using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) }; request.Headers.Add("Origin", "http://localhost");
            if (key is not null) request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request);
        }
        var key = Guid.NewGuid().ToString("N");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, "/api/v1/cart/items", new { productId = product.Id, quantity = 1 }, key)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/account/register", new { fullName = "Cliente", email = $"cart-{suffix}@example.test", phone = "11999999999", cpf = (string?)null, password = "StrongPassword1!", confirmPassword = "StrongPassword1!" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, "/api/v1/cart/items", new { productId = hidden.Id, quantity = 1 }, Guid.NewGuid().ToString("N"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, "/api/v1/cart/items", new { productId = product.Id, quantity = 1 }, key)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, "/api/v1/cart/items", new { productId = product.Id, quantity = 1 }, key)).StatusCode);
        using var cart = System.Text.Json.JsonDocument.Parse(await client.GetStringAsync("/api/v1/cart"));
        var item = Assert.Single(cart.RootElement.GetProperty("items").EnumerateArray()); var itemId = item.GetProperty("id").GetGuid();
        Assert.Equal(1, item.GetProperty("quantity").GetInt32()); Assert.Equal(System.Text.Json.JsonValueKind.Null, item.GetProperty("price").ValueKind);
        Assert.True(item.GetProperty("isConsultation").GetBoolean()); Assert.False(item.GetProperty("productUnavailable").GetBoolean()); Assert.True(item.GetProperty("needsReview").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Patch, $"/api/v1/cart/items/{itemId}", new { quantity = 3 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Patch, $"/api/v1/cart/items/{itemId}", new { quantity = 3, reviewedUnitPrice = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, "/api/v1/checkout/quote", new { cep = "01001000" })).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope()) { var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>(); var updated = await db.Products.SingleAsync(x => x.Id == product.Id); updated.Published = true; updated.Price = 15m; updated.PriceSourceReference = "fonte de teste"; await db.SaveChangesAsync(); }
        using var priced = System.Text.Json.JsonDocument.Parse(await client.GetStringAsync("/api/v1/cart"));
        var pricedItem = Assert.Single(priced.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(15m, pricedItem.GetProperty("price").GetDecimal()); Assert.True(pricedItem.GetProperty("needsReview").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Patch, $"/api/v1/cart/items/{itemId}", new { quantity = 3, reviewedUnitPrice = 15m })).StatusCode);
        using var reviewed = System.Text.Json.JsonDocument.Parse(await client.GetStringAsync("/api/v1/cart"));
        Assert.False(Assert.Single(reviewed.RootElement.GetProperty("items").EnumerateArray()).GetProperty("needsReview").GetBoolean());
    }

    [Fact]
    public async Task Saves_address_and_product_for_authenticated_customer_without_stock()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE") ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-request-{Guid.NewGuid():N}"));
        });
        var suffix = Guid.NewGuid().ToString("N");
        var product = new Product { Name = "Peça", Slug = suffix, Sku = $"57BR-{suffix}", Category = new Category { Name = "Teste", Slug = suffix }, Brand = new Brand { Name = "Teste", Slug = suffix }, CatalogVisible = true, Inventory = new InventoryItem() };
        await using (var scope = factory.Services.CreateAsyncScope()) { var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>(); await db.Database.MigrateAsync(); db.Products.Add(product); await db.SaveChangesAsync(); }
        using var client = factory.CreateClient();
        async Task<HttpResponseMessage> Post(string path, object body) { using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) }; request.Headers.Add("Origin", "http://localhost"); return await client.SendAsync(request); }
        var address = new { quantity = 2, cep = "01001-000", street = "Rua A", number = "10", complement = "", neighborhood = "Centro", city = "São Paulo", state = "sp" };
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post($"/api/v1/products/{product.Id}/purchase-requests", address)).StatusCode);
        var email = $"{suffix}@example.test";
        Assert.Equal(HttpStatusCode.OK, (await Post("/api/v1/account/register", new { fullName = "Cliente Teste", email, phone = "11999999999", cpf = (string?)null, password = "StrongPassword1!", confirmPassword = "StrongPassword1!" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post($"/api/v1/products/{product.Id}/purchase-requests", new { quantity = 2, cep = "123", street = "Rua A", number = "10", neighborhood = "Centro", city = "São Paulo", state = "SP" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post($"/api/v1/products/{Guid.NewGuid()}/purchase-requests", address)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await Post($"/api/v1/products/{product.Id}/purchase-requests", address)).StatusCode);
        await using var verify = factory.Services.CreateAsyncScope();
        var dbVerify = verify.ServiceProvider.GetRequiredService<StoreDbContext>();
        var saved = await dbVerify.ProductPurchaseRequests.SingleAsync(x => x.ProductId == product.Id);
        Assert.Equal("01001000", saved.Cep); Assert.Equal("SP", saved.State); Assert.Equal(2, saved.Quantity);
        Assert.Equal(email, (await dbVerify.Users.SingleAsync(x => x.Id == saved.UserId)).Email);
    }
}

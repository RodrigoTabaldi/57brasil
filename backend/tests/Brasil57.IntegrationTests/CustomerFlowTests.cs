using System.Net;
using System.Net.Http.Json;
using Brasil57.Domain;
using Brasil57.Application;
using Brasil57.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Brasil57.IntegrationTests;

public sealed class CustomerFlowTests
{
    [Fact]
    public async Task Addresses_are_isolated_validated_and_consistent_when_default_is_changed_concurrently()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-address-{Guid.NewGuid():N}"));
            builder.ConfigureServices(services => services.ConfigureApplicationCookie(options => options.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.SameAsRequest));
        });
        await using (var scope = factory.Services.CreateAsyncScope()) await scope.ServiceProvider.GetRequiredService<StoreDbContext>().Database.MigrateAsync();
        using var owner = factory.CreateClient(); using var stranger = factory.CreateClient(); using var anonymous = factory.CreateClient();
        var email = $"address-{Guid.NewGuid():N}@example.test";
        var otherEmail = $"address-{Guid.NewGuid():N}@example.test";
        object Registration(string mail) => new { fullName = "Cliente Teste", email = mail, phone = "11999999999", cpf = (string?)null, password = "StrongPassword1!", confirmPassword = "StrongPassword1!" };
        Assert.Equal(HttpStatusCode.OK, (await Post(owner, "/api/v1/account/register", Registration(email))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(stranger, "/api/v1/account/register", Registration(otherEmail))).StatusCode);
        object Address(string street, bool primary, string cep = "01001000") => new { recipient = "Destinatário", cpf = (string?)null, phone = "11999999999", cep, street, number = "10", complement = (string?)null, neighborhood = "Sé", city = "São Paulo", state = "SP", isDefault = primary };
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/account/addresses")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(owner, "/api/v1/account/addresses", Address("Rua A", false, "123"))).StatusCode);
        using var noOrigin = await owner.PostAsJsonAsync("/api/v1/account/addresses", Address("Rua A", false));
        Assert.Equal(HttpStatusCode.Forbidden, noOrigin.StatusCode);
        var created = await Task.WhenAll(Post(owner, "/api/v1/account/addresses", Address("Rua A", true)), Post(owner, "/api/v1/account/addresses", Address("Rua B", true)));
        Assert.All(created, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        using var firstJson = System.Text.Json.JsonDocument.Parse(await created[0].Content.ReadAsStringAsync());
        var firstId = firstJson.RootElement.GetProperty("id").GetGuid();
        using (var list = System.Text.Json.JsonDocument.Parse(await owner.GetStringAsync("/api/v1/account/addresses"))) {
            Assert.Equal(2, list.RootElement.GetArrayLength());
            Assert.Single(list.RootElement.EnumerateArray(), x => x.GetProperty("isDefault").GetBoolean());
        }
        async Task<HttpResponseMessage> Modify(HttpClient client, HttpMethod method, Guid id, object? value = null) {
            using var request = new HttpRequestMessage(method, $"/api/v1/account/addresses/{id}") { Content = value is null ? null : JsonContent.Create(value) };
            request.Headers.Add("Origin", "http://localhost"); return await client.SendAsync(request);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await Modify(stranger, HttpMethod.Put, firstId, Address("Invadida", true))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Modify(stranger, HttpMethod.Delete, firstId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Modify(owner, HttpMethod.Put, firstId, Address("Rua atualizada", true))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(owner, "/api/v1/account/logout", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(owner, "/api/v1/account/login", new { email, password = "StrongPassword1!" })).StatusCode);
        using (var list = System.Text.Json.JsonDocument.Parse(await owner.GetStringAsync("/api/v1/account/addresses"))) {
            var updated = Assert.Single(list.RootElement.EnumerateArray(), x => x.GetProperty("id").GetGuid() == firstId);
            Assert.Equal("Rua atualizada", updated.GetProperty("street").GetString());
            Assert.True(updated.GetProperty("isDefault").GetBoolean());
            Assert.Single(list.RootElement.EnumerateArray(), x => x.GetProperty("isDefault").GetBoolean());
        }
        Assert.Equal(HttpStatusCode.NoContent, (await Modify(owner, HttpMethod.Delete, firstId)).StatusCode);
        using (var list = System.Text.Json.JsonDocument.Parse(await owner.GetStringAsync("/api/v1/account/addresses"))) Assert.DoesNotContain(list.RootElement.EnumerateArray(), x => x.GetProperty("id").GetGuid() == firstId);
    }

    [Fact]
    public async Task Password_recovery_does_not_disclose_account_when_smtp_fails()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-reset-{Guid.NewGuid():N}"));
            builder.UseSetting("Smtp:Host", "127.0.0.1");
            builder.UseSetting("Smtp:Port", "1");
            builder.UseSetting("Smtp:From", "noreply@example.test");
            builder.UseSetting("Storefront:Url", "http://localhost");
        });
        var email = $"reset-{Guid.NewGuid():N}@example.test";
        await using (var scope = factory.Services.CreateAsyncScope()) {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            await db.Database.MigrateAsync();
            var user = new StoreUser { UserName = email, Email = email, FullName = "Teste" };
            Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<StoreUser>>().CreateAsync(user, "StrongPassword1!")).Succeeded);
        }
        using var client = factory.CreateClient();
        using var existing = await Post(client, "/api/v1/account/forgot-password", new { email });
        using var missing = await Post(client, "/api/v1/account/forgot-password", new { email = $"missing-{Guid.NewGuid():N}@example.test" });
        Assert.Equal(HttpStatusCode.Accepted, existing.StatusCode);
        Assert.Equal(existing.StatusCode, missing.StatusCode);
        Assert.Equal(await existing.Content.ReadAsStringAsync(), await missing.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Visitor_registers_replays_cart_action_and_recovers_account_without_cross_user_access()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE")
            ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE para um PostgreSQL descartável.");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-customer-{Guid.NewGuid():N}"));
            builder.ConfigureServices(services => {
                services.AddSingleton<IShippingProvider, TestShipping>();
                services.ConfigureApplicationCookie(options => options.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.SameAsRequest);
            });
        });
        Guid productId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            await db.Database.MigrateAsync();
            var suffix = Guid.NewGuid().ToString("N");
            var product = new Product { Name = "Peça de teste", Slug = $"customer-{suffix}", Sku = $"CUSTOMER-{suffix}", Category = new Category { Name = "Teste", Slug = $"category-{suffix}" }, Brand = new Brand { Name = "Teste", Slug = $"brand-{suffix}" }, Price = 25m, PriceSourceReference = "fonte", WeightKg = 1, WidthCm = 1, HeightCm = 1, LengthCm = 1, Published = true, Inventory = new InventoryItem { OnHand = 0 } };
            db.Products.Add(product); await db.SaveChangesAsync(); productId = product.Id;
        }
        using var customer = factory.CreateClient();
        using var other = factory.CreateClient();
        var email = $"customer-{Guid.NewGuid():N}@example.test";
        var otherEmail = $"other-{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync("/api/v1/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await customer.GetAsync("/api/v1/cart")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Add(customer, productId, Guid.NewGuid().ToString())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(customer, "/api/v1/account/register", new { fullName = "Cliente Teste", email, phone = "+5566996308666", cpf = (string?)null, password = "StrongPassword1!", confirmPassword = "StrongPassword1!" })).StatusCode);
        var address = new { recipient = "Cliente Teste", cpf = (string?)null, phone = "11999999999", cep = "01001000", street = "Praça da Sé", number = "1", complement = (string?)null, neighborhood = "Sé", city = "São Paulo", state = "SP", isDefault = true };
        using var addressCreated = await Post(customer, "/api/v1/account/addresses", address);
        Assert.Equal(HttpStatusCode.Created, addressCreated.StatusCode);
        using var addressJson = System.Text.Json.JsonDocument.Parse(await addressCreated.Content.ReadAsStringAsync());
        var addressId = addressJson.RootElement.GetProperty("id").GetGuid();
        Assert.Equal("66996308666", (await customer.GetFromJsonAsync<ProfileResponse>("/api/v1/account/me"))!.PhoneNumber);
        var key = Guid.NewGuid().ToString();
        var requests = await Task.WhenAll(Add(customer, productId, key), Add(customer, productId, key));
        Assert.All(requests, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        var cart = await customer.GetFromJsonAsync<CartResponse>("/api/v1/cart");
        var item = Assert.Single(cart!.Items); Assert.Equal(1, item.Quantity); Assert.Equal(25m, cart.Subtotal);
        Assert.Equal(HttpStatusCode.Conflict, (await Add(customer, productId, key, 2)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope()) {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var product = await db.Products.FindAsync(productId); product!.Price = 30m; await db.SaveChangesAsync();
        }
        using (var changed = System.Text.Json.JsonDocument.Parse(await customer.GetStringAsync("/api/v1/cart"))) {
            Assert.Equal(30m, changed.RootElement.GetProperty("subtotal").GetDecimal());
            Assert.True(changed.RootElement.GetProperty("items")[0].GetProperty("needsReview").GetBoolean());
        }
        using (var stale = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/cart/items/{item.Id}") { Content = JsonContent.Create(new { quantity = 1, reviewedUnitPrice = 25m }) }) {
            stale.Headers.Add("Origin", "http://localhost"); Assert.Equal(HttpStatusCode.Conflict, (await customer.SendAsync(stale)).StatusCode);
        }
        using (var review = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/cart/items/{item.Id}") { Content = JsonContent.Create(new { quantity = 1, reviewedUnitPrice = 30m }) }) {
            review.Headers.Add("Origin", "http://localhost"); Assert.Equal(HttpStatusCode.NoContent, (await customer.SendAsync(review)).StatusCode);
        }
        using (var reviewed = System.Text.Json.JsonDocument.Parse(await customer.GetStringAsync("/api/v1/cart")))
            Assert.False(reviewed.RootElement.GetProperty("items")[0].GetProperty("needsReview").GetBoolean());
        await using (var scope = factory.Services.CreateAsyncScope()) {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var product = await db.Products.FindAsync(productId); product!.Inactive = true; await db.SaveChangesAsync();
        }
        using (var inactive = System.Text.Json.JsonDocument.Parse(await customer.GetStringAsync("/api/v1/cart"))) {
            Assert.True(inactive.RootElement.GetProperty("items")[0].GetProperty("productUnavailable").GetBoolean());
            Assert.Equal(System.Text.Json.JsonValueKind.Null, inactive.RootElement.GetProperty("items")[0].GetProperty("price").ValueKind);
        }
        await using (var scope = factory.Services.CreateAsyncScope()) {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var product = await db.Products.FindAsync(productId); product!.Inactive = false; await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NoContent, (await Post(customer, "/api/v1/account/logout", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await customer.GetAsync("/api/v1/cart")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(customer, "/api/v1/account/login", new { email, password = "WrongPassword1!" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(customer, "/api/v1/account/login", new { email, password = "StrongPassword1!" })).StatusCode);
        using (var savedAddresses = System.Text.Json.JsonDocument.Parse(await customer.GetStringAsync("/api/v1/account/addresses")))
            Assert.Contains(savedAddresses.RootElement.EnumerateArray(), x => x.GetProperty("id").GetGuid() == addressId && x.GetProperty("isDefault").GetBoolean());
        Assert.Equal(email, (await customer.GetFromJsonAsync<ProfileResponse>("/api/v1/account/me"))!.Email);
        Assert.Single((await customer.GetFromJsonAsync<CartResponse>("/api/v1/cart"))!.Items);
        Assert.Equal(HttpStatusCode.OK, (await Post(other, "/api/v1/account/register", new { fullName = "Outro Cliente", email = otherEmail, phone = "11999999998", cpf = (string?)null, password = "StrongPassword1!", confirmPassword = "StrongPassword1!" })).StatusCode);
        using (var otherAddresses = System.Text.Json.JsonDocument.Parse(await other.GetStringAsync("/api/v1/account/addresses"))) Assert.Empty(otherAddresses.RootElement.EnumerateArray());
        using (var addressDelete = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/account/addresses/{addressId}")) {
            addressDelete.Headers.Add("Origin", "http://localhost"); Assert.Equal(HttpStatusCode.NotFound, (await other.SendAsync(addressDelete)).StatusCode);
        }
        using (var addressUpdate = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/account/addresses/{addressId}") { Content = JsonContent.Create(address) }) {
            addressUpdate.Headers.Add("Origin", "http://localhost"); Assert.Equal(HttpStatusCode.NotFound, (await other.SendAsync(addressUpdate)).StatusCode);
        }
        using (var invalid = new HttpRequestMessage(HttpMethod.Patch, "/api/v1/account/me") { Content = JsonContent.Create(new { fullName = (string?)null, phone = "11999999998", cpf = (string?)null }) }) { invalid.Headers.Add("Origin", "http://localhost"); Assert.Equal(HttpStatusCode.BadRequest, (await other.SendAsync(invalid)).StatusCode); }
        using (var update = new HttpRequestMessage(HttpMethod.Patch, "/api/v1/account/me") { Content = JsonContent.Create(new { fullName = "Outro Atualizado", phone = "11999999998", cpf = (string?)null }) }) { update.Headers.Add("Origin", "http://localhost"); Assert.Equal(HttpStatusCode.OK, (await other.SendAsync(update)).StatusCode); }
        Assert.Equal(email, (await customer.GetFromJsonAsync<ProfileResponse>("/api/v1/account/me"))!.Email);
        Assert.Equal(otherEmail, (await other.GetFromJsonAsync<ProfileResponse>("/api/v1/account/me"))!.Email);
        Assert.Empty((await other.GetFromJsonAsync<CartResponse>("/api/v1/cart"))!.Items);
        var orderInput = new { address = new { cep = "01001000", street = "Rua histórica", number = "1", complement = (string?)null, neighborhood = "Centro", city = "São Paulo", state = "SP" }, shippingServiceId = "delivery", reviewedShippingPrice = 5m, reviewedItems = new[] { new { productId, quantity = 1, unitPrice = 30m } }, shippingTotal = 0, itemsTotal = 0 };
        var orderKey = Guid.NewGuid().ToString("N");
        async Task<HttpResponseMessage> CreateOrder(HttpClient client, object input, string key) {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/orders") { Content = JsonContent.Create(input) };
            request.Headers.Add("Origin", "http://localhost"); request.Headers.Add("Idempotency-Key", key); return await client.SendAsync(request);
        }
        using (var anonymous = factory.CreateClient()) Assert.Equal(HttpStatusCode.Unauthorized, (await CreateOrder(anonymous, orderInput, orderKey)).StatusCode);
        var created = await CreateOrder(customer, orderInput, orderKey);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var orderId = (await created.Content.ReadFromJsonAsync<OrderResponse>())!.Id;
        Assert.Equal(HttpStatusCode.OK, (await CreateOrder(customer, orderInput, orderKey)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await CreateOrder(other, orderInput, orderKey)).StatusCode);
        var response = await customer.GetAsync($"/api/v1/orders/{orderId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        using var orderJson = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Rua histórica", orderJson.RootElement.GetProperty("shippingStreet").GetString());
        Assert.Equal("Peça de teste", orderJson.RootElement.GetProperty("items")[0].GetProperty("name").GetString());
        Assert.Equal(35m, orderJson.RootElement.GetProperty("total").GetDecimal());
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/orders/{orderId}")).StatusCode);
        using (var ownOrders = System.Text.Json.JsonDocument.Parse(await customer.GetStringAsync("/api/v1/orders")))
            Assert.Contains(ownOrders.RootElement.EnumerateArray(), x => x.GetProperty("id").GetGuid() == orderId);
        using (var otherOrders = System.Text.Json.JsonDocument.Parse(await other.GetStringAsync("/api/v1/orders")))
            Assert.DoesNotContain(otherOrders.RootElement.EnumerateArray(), x => x.GetProperty("id").GetGuid() == orderId);
        using (var anonymous = factory.CreateClient())
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/v1/orders/{orderId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/orders")).StatusCode);
        }
        using var delete = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/cart/items/{item.Id}"); delete.Headers.Add("Origin", "http://localhost");
        Assert.Equal(HttpStatusCode.NotFound, (await other.SendAsync(delete)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Add(customer, productId, Guid.NewGuid().ToString(), 3)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope()) {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var user = await scope.ServiceProvider.GetRequiredService<UserManager<StoreUser>>().FindByEmailAsync(email);
            var expired = await db.Carts.SingleAsync(c => c.UserId == user!.Id);
            expired.ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1); await db.SaveChangesAsync();
        }
        Assert.Empty((await customer.GetFromJsonAsync<CartResponse>("/api/v1/cart"))!.Items);
        Assert.Equal(HttpStatusCode.NoContent, (await Add(customer, productId, Guid.NewGuid().ToString())).StatusCode);
        var renewed = await customer.GetFromJsonAsync<CartResponse>("/api/v1/cart");
        Assert.Equal(1, Assert.Single(renewed!.Items).Quantity);
        string token;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<StoreUser>>();
            token = await users.GeneratePasswordResetTokenAsync((await users.FindByEmailAsync(email))!);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await Post(customer, "/api/v1/account/reset-password", new { email, token, password = "NewStrongPassword1!" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(customer, "/api/v1/account/reset-password", new { email, token, password = "AnotherPassword1!" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await customer.GetAsync("/api/v1/account/me")).StatusCode);
    }
    [Fact]
    public async Task Cart_routes_sum_multiple_products_and_persist_quantity_and_removal()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE") ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE.");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:Default", connection));
        Guid firstId, secondId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            await db.Database.MigrateAsync();
            var suffix = Guid.NewGuid().ToString("N");
            var category = new Category { Name = "Teste", Slug = $"cart-category-{suffix}" };
            var brand = new Brand { Name = "Teste", Slug = $"cart-brand-{suffix}" };
            var first = new Product { Name = "Primeiro", Slug = $"cart-first-{suffix}", Sku = $"CART-FIRST-{suffix}", Category = category, Brand = brand, Price = 50m, PriceSourceReference = "fonte", Published = true };
            var second = new Product { Name = "Segundo", Slug = $"cart-second-{suffix}", Sku = $"CART-SECOND-{suffix}", Category = category, Brand = brand, Price = 30m, PriceSourceReference = "fonte", Published = true };
            db.Products.AddRange(first, second); await db.SaveChangesAsync(); firstId = first.Id; secondId = second.Id;
        }
        using var customer = factory.CreateClient();
        var email = $"cart-{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.OK, (await Post(customer, "/api/v1/account/register", new { fullName = "Cliente Teste", email, phone = "11999999999", cpf = (string?)null, password = "StrongPassword1!", confirmPassword = "StrongPassword1!" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Add(customer, firstId, Guid.NewGuid().ToString(), 2)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Add(customer, secondId, Guid.NewGuid().ToString())).StatusCode);
        var cart = (await customer.GetFromJsonAsync<CartResponse>("/api/v1/cart"))!;
        Assert.Equal(2, cart.Items.Count); Assert.Equal(130m, cart.Subtotal);
        var firstItem = cart.Items.Single(x => x.Quantity == 2);
        using (var patch = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/cart/items/{firstItem.Id}") { Content = JsonContent.Create(new { quantity = 3 }) }) {
            patch.Headers.Add("Origin", "http://localhost"); Assert.Equal(HttpStatusCode.NoContent, (await customer.SendAsync(patch)).StatusCode);
        }
        Assert.Equal(180m, (await customer.GetFromJsonAsync<CartResponse>("/api/v1/cart"))!.Subtotal);
        using (var delete = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/cart/items/{firstItem.Id}")) {
            delete.Headers.Add("Origin", "http://localhost"); Assert.Equal(HttpStatusCode.NoContent, (await customer.SendAsync(delete)).StatusCode);
        }
        cart = (await customer.GetFromJsonAsync<CartResponse>("/api/v1/cart"))!;
        Assert.Single(cart.Items); Assert.Equal(30m, cart.Subtotal);
    }
    [Fact]
    public async Task Registration_rejects_missing_name_and_duplicate_email()
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE") ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE.");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:Default", connection));
        using var client = factory.CreateClient();
        var email = $"duplicate-{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, "/api/v1/account/register", new { fullName = (string?)null, email, phone = "11999999999", cpf = (string?)null, password = "StrongPassword1!", confirmPassword = "StrongPassword1!" })).StatusCode);
        var input = new { fullName = "Cliente Teste", email, phone = "11999999999", cpf = (string?)null, password = "StrongPassword1!", confirmPassword = "StrongPassword1!" };
        Assert.Equal(HttpStatusCode.OK, (await Post(client, "/api/v1/account/register", input)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, "/api/v1/account/register", input)).StatusCode);
    }
    static async Task<HttpResponseMessage> Post(HttpClient client, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Origin", "http://localhost"); return await client.SendAsync(request);
    }
    static async Task<HttpResponseMessage> Add(HttpClient client, Guid productId, string key, int quantity = 1)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cart/items") { Content = JsonContent.Create(new { productId, quantity }) };
        request.Headers.Add("Origin", "http://localhost"); request.Headers.Add("Idempotency-Key", key); return await client.SendAsync(request);
    }
    sealed record CartResponse(List<CartItemResponse> Items, decimal Subtotal);
    sealed record CartItemResponse(Guid Id, int Quantity);
    sealed record ProfileResponse(string Email, string PhoneNumber);
    sealed record OrderResponse(Guid Id);
    sealed class TestShipping : IShippingProvider
    {
        public Task<IReadOnlyList<ShippingOption>> QuoteAsync(string cep, IReadOnlyList<ShippingProduct> products, CancellationToken ct) => Task.FromResult<IReadOnlyList<ShippingOption>>([new("delivery", "Entrega", 5m, 4)]);
    }
}

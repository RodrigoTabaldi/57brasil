using System.Net;
using System.Net.Http.Json;
using Brasil57.Application;
using Brasil57.Domain;
using Brasil57.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Brasil57.IntegrationTests;

public sealed class OrderEndpointTests
{
    private sealed class Shipping : IShippingProvider
    {
        public bool Fail { get; set; }
        public TaskCompletionSource? Started { get; set; }
        public TaskCompletionSource? Continue { get; set; }
        public async Task<IReadOnlyList<ShippingOption>> QuoteAsync(string cep, IReadOnlyList<ShippingProduct> products, CancellationToken ct)
        {
            if (Fail) throw new HttpRequestException("Indisponível");
            Started?.TrySetResult();
            if (Continue is not null) await Continue.Task.WaitAsync(ct);
            return [new ShippingOption("delivery", "Entrega", 6m, 3)];
        }
    }
    static readonly object ValidOrder = new { address = new { cep = "01001000", street = "Rua A", number = "10", complement = "Apto 2", neighborhood = "Centro", city = "São Paulo", state = "SP" }, shippingServiceId = "delivery" };
    static readonly object InvalidOrder = new { address = new { cep = "123", street = "Rua A", number = "10", neighborhood = "Centro", city = "São Paulo", state = "SP" }, shippingServiceId = "delivery" };
    static HttpRequestMessage Request(HttpMethod method, string path, object input, string? key = null, string origin = "http://localhost")
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(input) };
        request.Headers.Add("Origin", origin);
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        return request;
    }
    static async Task<(WebApplicationFactory<Program> Factory, HttpClient Client, Guid CartId, Guid ItemId)> Setup(IShippingProvider shipping, string environment = "Testing")
    {
        var connection = Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE") ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE.");
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:Default", connection);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"orders-api-{Guid.NewGuid():N}"));
            builder.ConfigureServices(services => {
                services.AddSingleton<IShippingProvider>(shipping);
                services.ConfigureApplicationCookie(options => options.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.SameAsRequest);
            });
        });
        var email = $"orders-{Guid.NewGuid():N}@example.test";
        Guid cartId, itemId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            await db.Database.MigrateAsync();
            var user = new StoreUser { UserName = email, Email = email, FullName = "Cliente", PhoneNumber = "11999999999" };
            Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<StoreUser>>().CreateAsync(user, "StrongPassword1!")).Succeeded);
            var product = new Product { Name = "Produto", Sku = $"SKU-{Guid.NewGuid():N}", Slug = $"product-{Guid.NewGuid():N}", Price = 20, PriceSourceReference = "tabela de preço", Published = true, WeightKg = 1, WidthCm = 1, HeightCm = 1, LengthCm = 1, Category = new Category { Name = "Categoria", Slug = $"cat-{Guid.NewGuid():N}" }, Brand = new Brand { Name = "Marca", Slug = $"brand-{Guid.NewGuid():N}" }, Inventory = new InventoryItem() };
            var cart = new Cart { UserId = user.Id, Items = [new CartItem { Product = product, Quantity = 1, ReviewedUnitPrice = product.Price }] };
            db.Carts.Add(cart); await db.SaveChangesAsync(); cartId = cart.Id; itemId = cart.Items[0].Id;
        }
        var client = factory.CreateClient();
        using var login = Request(HttpMethod.Post, "/api/v1/account/login", new { email, password = "StrongPassword1!" });
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(login)).StatusCode);
        return (factory, client, cartId, itemId);
    }
    private sealed class QuoteHandler : HttpMessageHandler
    {
        public decimal Price { get; set; } = 6m;
        public List<string> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            var payload = System.Text.Json.JsonSerializer.Serialize(new[] { new { id = 1, name = "Entrega", custom_price = Price.ToString(System.Globalization.CultureInfo.InvariantCulture), custom_delivery_time = 3 } });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json") };
        }
    }
    [Fact]
    public async Task Multi_product_quote_is_recalculated_and_persisted_with_server_prices()
    {
        var handler = new QuoteHandler();
        var provider = new MelhorEnvioShippingProvider(new HttpClient(handler), "test-token", "01001000", "57Brasil (teste@example.test)", true);
        var (factory, client, cartId, _) = await Setup(provider);
        using (factory) using (client)
        {
            await using (var scope = factory.Services.CreateAsyncScope()) {
                var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
                var product = new Product { Name = "Outro produto", Sku = $"SKU-{Guid.NewGuid():N}", Slug = $"product-{Guid.NewGuid():N}", Price = 12, PriceSourceReference = "tabela de preço", Published = true, WeightKg = 2, WidthCm = 10, HeightCm = 20, LengthCm = 30, Category = new Category { Name = "Categoria", Slug = $"cat-{Guid.NewGuid():N}" }, Brand = new Brand { Name = "Marca", Slug = $"brand-{Guid.NewGuid():N}" }, Inventory = new InventoryItem() };
                db.CartItems.Add(new CartItem { CartId = cartId, Product = product, Quantity = 2, ReviewedUnitPrice = 12m }); await db.SaveChangesAsync();
            }
            using (var quote = Request(HttpMethod.Post, "/api/v1/checkout/quote", new { cep = "20040002", price = 0, shippingTotal = 0 })) {
                using var response = await client.SendAsync(quote); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                using var result = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                Assert.Equal(6m, result.RootElement[0].GetProperty("price").GetDecimal());
            }
            using (var payload = System.Text.Json.JsonDocument.Parse(Assert.Single(handler.Requests))) {
                var products = payload.RootElement.GetProperty("products"); Assert.Equal(2, products.GetArrayLength());
                Assert.Contains(products.EnumerateArray(), p => p.GetProperty("quantity").GetInt32() == 2 && p.GetProperty("insurance_value").GetDecimal() == 12m);
                Assert.Equal("20040002", payload.RootElement.GetProperty("to").GetProperty("postal_code").GetString());
            }
            handler.Price = 8m;
            var address = new { cep = "20040002", street = "Rua A", number = "10", neighborhood = "Centro", city = "Rio de Janeiro", state = "RJ" };
            var review = new { address, shippingServiceId = "1", reviewedShippingPrice = 6m, shippingTotal = 0, itemsTotal = 0 };
            using (var stale = Request(HttpMethod.Post, "/api/v1/orders", review, Guid.NewGuid().ToString("N"))) Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(stale)).StatusCode);
            await using (var scope = factory.Services.CreateAsyncScope()) Assert.False(await scope.ServiceProvider.GetRequiredService<StoreDbContext>().Orders.AnyAsync(x => x.CartId == cartId));
            var updated = new { address, shippingServiceId = "1", reviewedShippingPrice = 8m, shippingTotal = 0, itemsTotal = 0 };
            using (var create = Request(HttpMethod.Post, "/api/v1/orders", updated, Guid.NewGuid().ToString("N"))) Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(create)).StatusCode);
            await using (var scope = factory.Services.CreateAsyncScope()) {
                var order = await scope.ServiceProvider.GetRequiredService<StoreDbContext>().Orders.Include(x => x.Items).SingleAsync(x => x.CartId == cartId);
                Assert.Equal(44m, order.ItemsTotal); Assert.Equal(8m, order.ShippingTotal); Assert.Equal("1", order.ShippingServiceId); Assert.Equal(2, order.Items.Count);
            }
            Assert.Equal(3, handler.Requests.Count);
        }
    }
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Order_creation_is_disabled_outside_testing(string environment)
    {
        var (factory, client, cartId, _) = await Setup(new Shipping(), environment);
        using (factory) using (client)
        {
            using var request = Request(HttpMethod.Post, "/api/v1/orders", ValidOrder, Guid.NewGuid().ToString("N"));
            Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(request)).StatusCode);
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            Assert.False(await db.Orders.AnyAsync(x => x.CartId == cartId));
            Assert.Equal(1, await db.CartItems.CountAsync(x => x.CartId == cartId));
        }
    }
    [Fact]
    public async Task Invalid_requests_and_shipping_failure_do_not_create_order_or_empty_cart()
    {
        var shipping = new Shipping { Fail = true };
        var (factory, client, cartId, _) = await Setup(shipping);
        using (factory) using (client)
        {
            var key = Guid.NewGuid().ToString("N");
            using (var invalidOrigin = Request(HttpMethod.Post, "/api/v1/orders", ValidOrder, key, "http://evil.example")) Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(invalidOrigin)).StatusCode);
            using (var differentAccount = Request(HttpMethod.Post, "/api/v1/orders", new { accountId = Guid.NewGuid(), address = new { cep = "01001000", street = "Rua A", number = "10", neighborhood = "Centro", city = "São Paulo", state = "SP" }, shippingServiceId = "delivery" }, key)) Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(differentAccount)).StatusCode);
            using (var missingKey = Request(HttpMethod.Post, "/api/v1/orders", ValidOrder)) Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(missingKey)).StatusCode);
            using (var invalid = Request(HttpMethod.Post, "/api/v1/orders", InvalidOrder, key)) Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(invalid)).StatusCode);
            using (var failure = Request(HttpMethod.Post, "/api/v1/orders", ValidOrder, key)) Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.SendAsync(failure)).StatusCode);
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
                Assert.False(await db.Orders.AnyAsync(x => x.CartId == cartId));
                Assert.Equal(1, await db.CartItems.CountAsync(x => x.CartId == cartId));
            }
            shipping.Fail = false;
            using var retry = Request(HttpMethod.Post, "/api/v1/orders", ValidOrder, key);
            Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(retry)).StatusCode);
            using var replay = Request(HttpMethod.Post, "/api/v1/orders", ValidOrder, key);
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(replay)).StatusCode);
        }
    }
    [Fact]
    public async Task Concurrent_requests_replay_and_cart_mutation_conflicts_stale_quote()
    {
        var shipping = new Shipping { Started = new(TaskCreationOptions.RunContinuationsAsynchronously), Continue = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var (factory, client, cartId, itemId) = await Setup(shipping);
        using (factory) using (client)
        {
            var key = Guid.NewGuid().ToString("N");
            using var first = Request(HttpMethod.Post, "/api/v1/orders", ValidOrder, key);
            using var patch = Request(HttpMethod.Patch, $"/api/v1/cart/items/{itemId}", new { quantity = 2 });
            var creating = client.SendAsync(first);
            try
            {
                await shipping.Started!.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(patch)).StatusCode);
                shipping.Continue!.TrySetResult();
                Assert.Equal(HttpStatusCode.Conflict, (await creating).StatusCode);
            }
            finally { shipping.Continue!.TrySetResult(); }
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            Assert.False(await db.Orders.AnyAsync(x => x.CartId == cartId));
            Assert.Equal(2, (await db.CartItems.SingleAsync(x => x.Id == itemId)).Quantity);
        }

        var concurrentShipping = new Shipping { Started = new(TaskCreationOptions.RunContinuationsAsynchronously), Continue = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var (factory2, client2, cartId2, _) = await Setup(concurrentShipping);
        using (factory2) using (client2)
        {
            var key = Guid.NewGuid().ToString("N");
            using var first = Request(HttpMethod.Post, "/api/v1/orders", ValidOrder, key);
            using var second = Request(HttpMethod.Post, "/api/v1/orders", ValidOrder, key);
            var creating = client2.SendAsync(first);
            try
            {
                await concurrentShipping.Started!.Task.WaitAsync(TimeSpan.FromSeconds(10));
                var replaying = client2.SendAsync(second);
                concurrentShipping.Continue!.TrySetResult();
                var statuses = new[] { (await creating).StatusCode, (await replaying).StatusCode };
                Assert.Contains(HttpStatusCode.Created, statuses);
                Assert.Contains(HttpStatusCode.OK, statuses);
            }
            finally { concurrentShipping.Continue!.TrySetResult(); }
            await using var scope = factory2.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var order = await db.Orders.Include(x => x.Items).SingleAsync(x => x.CartId == cartId2);
            Assert.Equal(1, Assert.Single(order.Items).Quantity);
            Assert.Equal(20m, order.ItemsTotal);
            Assert.Equal(6m, order.ShippingTotal);
            Assert.Equal(OrderStatus.AwaitingPayment, order.Status);
        }
    }
}

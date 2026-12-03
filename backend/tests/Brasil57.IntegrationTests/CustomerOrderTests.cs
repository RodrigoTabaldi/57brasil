using Brasil57.Application;
using Brasil57.Domain;
using Brasil57.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Brasil57.IntegrationTests;

public sealed class CustomerOrderTests
{
    sealed class Shipping : IShippingProvider
    {
        public Task<IReadOnlyList<ShippingOption>> QuoteAsync(string cep, IReadOnlyList<ShippingProduct> products, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ShippingOption>>([new("delivery", "Entrega", 7.50m, 4)]);
    }
    static DbContextOptions<StoreDbContext> Options() => new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(Environment.GetEnvironmentVariable("BRASIL57_TEST_DATABASE") ?? throw new InvalidOperationException("Defina BRASIL57_TEST_DATABASE.")).Options;
    static readonly OrderDeliveryAddress Address = new("01001000", "Rua original", "12", "Apto", "Centro", "São Paulo", "sp");

    [Fact]
    public async Task Creates_snapshot_without_stock_and_serializes_retries_and_cart_changes()
    {
        var options = Options();
        var user = new StoreUser { Id = Guid.NewGuid(), UserName = $"u-{Guid.NewGuid():N}", FullName = "Nome original", Email = $"{Guid.NewGuid():N}@example.test", PhoneNumber = "11999999999" };
        var product = new Product { Name = "Original", Slug = $"p-{Guid.NewGuid():N}", Sku = $"sku-{Guid.NewGuid():N}", Category = new Category { Name = "Teste", Slug = $"c-{Guid.NewGuid():N}" }, Brand = new Brand { Name = "Teste", Slug = $"b-{Guid.NewGuid():N}" }, Price = 20, PriceSourceReference = "fonte", Published = true, WeightKg = 1, HeightCm = 1, WidthCm = 1, LengthCm = 1, Inventory = new InventoryItem { OnHand = 0 } };
        var cart = new Cart { UserId = user.Id, Items = [new CartItem { Product = product, Quantity = 2, ReviewedUnitPrice = product.Price }] };
        await using (var db = new StoreDbContext(options)) { await db.Database.MigrateAsync(); db.Users.Add(user); db.Carts.Add(cart); await db.SaveChangesAsync(); }
        var key = Guid.NewGuid().ToString("N");
        await using (var db = new StoreDbContext(options)) {
            var staleReview = new[] { new OrderReviewItem(product.Id, 1, product.Price) };
            Assert.Equal(ReserveOrderOutcome.Conflict, (await new CustomerOrderService(db, new Shipping()).CreateAsync(user.Id, Address, "delivery", Guid.NewGuid().ToString("N"), CancellationToken.None, staleReview)).Outcome);
        }
        await using (var db = new StoreDbContext(options)) {
            var review = new[] { new OrderReviewItem(product.Id, 2, product.Price) };
            Assert.Equal(ReserveOrderOutcome.Conflict, (await new CustomerOrderService(db, new Shipping()).CreateAsync(user.Id, Address, "delivery", Guid.NewGuid().ToString("N"), CancellationToken.None, review, 1m)).Outcome);
        }
        async Task<ReserveOrderResult> Create(string k, OrderDeliveryAddress a) { await using var db = new StoreDbContext(options); return await new CustomerOrderService(db, new Shipping()).CreateAsync(user.Id, a, "delivery", k, CancellationToken.None); }
        var results = await Task.WhenAll(Create(key, Address), Create(key, Address));
        Assert.Contains(results, x => x.Outcome == ReserveOrderOutcome.Created);
        Assert.Contains(results, x => x.Outcome == ReserveOrderOutcome.Replayed);
        Assert.Equal(results[0].OrderId, results[1].OrderId);
        Assert.Equal(ReserveOrderOutcome.Conflict, (await Create(key, Address with { Number = "13" })).Outcome);
        Assert.Equal(ReserveOrderOutcome.EmptyCart, (await Create(Guid.NewGuid().ToString("N"), Address)).Outcome);
        await Assert.ThrowsAsync<ArgumentException>(() => Create(Guid.NewGuid().ToString("N"), Address with { Cep = "123" }));
        await Assert.ThrowsAsync<ArgumentException>(() => Create(Guid.NewGuid().ToString("N"), Address with { State = "XX" }));
        var originalSku = product.Sku;
        await using (var db = new StoreDbContext(options)) { var p = await db.Products.SingleAsync(x => x.Id == product.Id); p.Name = "Alterado"; p.Sku = $"changed-{Guid.NewGuid():N}"; p.Price = 99; var u = await db.Users.SingleAsync(x => x.Id == user.Id); u.FullName = "Alterado"; u.Email = $"changed-{Guid.NewGuid():N}@example.test"; u.PhoneNumber = "11888888888"; await db.SaveChangesAsync(); }
        await using var verify = new StoreDbContext(options);
        var order = await verify.Orders.Include(x => x.Items).SingleAsync(x => x.Id == results[0].OrderId);
        Assert.Equal(user.Id, order.BuyerAccountId); Assert.Equal("Nome original", order.BuyerName); Assert.Equal(user.Email, order.BuyerEmail); Assert.Equal(user.PhoneNumber, order.BuyerPhone); Assert.Equal("Rua original", order.ShippingStreet);
        Assert.Equal("delivery", order.ShippingServiceId); Assert.Equal("Entrega", order.ShippingServiceName);
        Assert.Equal(40m, order.ItemsTotal); Assert.Equal(7.50m, order.ShippingTotal);
        Assert.Equal("Original", Assert.Single(order.Items).Name); Assert.Equal(originalSku, order.Items[0].Sku); Assert.Equal(2, order.Items[0].Quantity); Assert.Equal(20m, order.Items[0].UnitPrice);
        Assert.Equal(0, await verify.Inventory.Where(x => x.ProductId == product.Id).Select(x => x.Reserved).SingleAsync());
        Assert.Empty(await verify.CartItems.Where(x => x.CartId == cart.Id).ToListAsync());
        await using (var db = new StoreDbContext(options)) { db.CartItems.Add(new CartItem { CartId = cart.Id, ProductId = product.Id, Quantity = 1, ReviewedUnitPrice = 99m }); await db.SaveChangesAsync(); }
        Assert.Equal(ReserveOrderOutcome.Created, (await Create(Guid.NewGuid().ToString("N"), Address)).Outcome);
        await using (var db = new StoreDbContext(options)) { db.CartItems.Add(new CartItem { CartId = cart.Id, ProductId = product.Id, Quantity = 1, ReviewedUnitPrice = 99m }); await db.SaveChangesAsync(); }
        var differentKeys = await Task.WhenAll(Create(Guid.NewGuid().ToString("N"), Address), Create(Guid.NewGuid().ToString("N"), Address));
        Assert.Single(differentKeys, x => x.Outcome == ReserveOrderOutcome.Created);
        Assert.Single(differentKeys, x => x.Outcome == ReserveOrderOutcome.EmptyCart);
    }

    [Fact]
    public async Task Rejects_unpublished_unverified_and_invalid_shipping_without_creating_order()
    {
        var options = Options();
        var user = new StoreUser { Id = Guid.NewGuid(), UserName = $"u-{Guid.NewGuid():N}", FullName = "Cliente", Email = $"{Guid.NewGuid():N}@example.test", PhoneNumber = "11999999999" };
        var product = new Product { Name = "Peça", Slug = $"p-{Guid.NewGuid():N}", Sku = $"s-{Guid.NewGuid():N}", Category = new Category { Name = "Teste", Slug = $"c-{Guid.NewGuid():N}" }, Brand = new Brand { Name = "Teste", Slug = $"b-{Guid.NewGuid():N}" }, Price = 10, Published = true, Inventory = new InventoryItem(), WeightKg = 1, HeightCm = 1, WidthCm = 1, LengthCm = 1 };
        var cart = new Cart { UserId = user.Id, Items = [new CartItem { Product = product, Quantity = 1, ReviewedUnitPrice = product.Price }] };
        await using (var db = new StoreDbContext(options)) { await db.Database.MigrateAsync(); db.Users.Add(user); db.Carts.Add(cart); await db.SaveChangesAsync(); }
        async Task<ReserveOrderResult> Create(string service) { await using var db = new StoreDbContext(options); return await new CustomerOrderService(db, new Shipping()).CreateAsync(user.Id, Address, service, Guid.NewGuid().ToString("N"), CancellationToken.None); }
        Assert.Equal(ReserveOrderOutcome.Conflict, (await Create("delivery")).Outcome);
        await using (var db = new StoreDbContext(options)) { var p = await db.Products.SingleAsync(x => x.Id == product.Id); p.PriceSourceReference = "fonte"; p.Published = false; await db.SaveChangesAsync(); }
        Assert.Equal(ReserveOrderOutcome.Conflict, (await Create("delivery")).Outcome);
        await using (var db = new StoreDbContext(options)) { var p = await db.Products.SingleAsync(x => x.Id == product.Id); p.Published = true; await db.SaveChangesAsync(); }
        Assert.Equal(ReserveOrderOutcome.Conflict, (await Create("unknown")).Outcome);
        await using var verify = new StoreDbContext(options);
        Assert.False(await verify.Orders.AnyAsync(x => x.CartId == cart.Id));
    }
}

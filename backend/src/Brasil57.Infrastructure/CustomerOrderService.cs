using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Brasil57.Application;
using Brasil57.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Brasil57.Infrastructure;

public sealed class CustomerOrderService(StoreDbContext db, IShippingProvider shipping)
{
    static readonly HashSet<string> States = new(StringComparer.Ordinal) { "AC", "AL", "AP", "AM", "BA", "CE", "DF", "ES", "GO", "MA", "MT", "MS", "MG", "PA", "PB", "PR", "PE", "PI", "RJ", "RN", "RS", "RO", "RR", "SC", "SP", "SE", "TO" };
    public async Task<ReserveOrderResult> CreateAsync(Guid userId, OrderDeliveryAddress address, string serviceId, string key, CancellationToken ct, IReadOnlyList<OrderReviewItem>? reviewedItems = null, decimal? reviewedShippingPrice = null)
    {
        static bool Text(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= max;
        if (userId == Guid.Empty || address is null || address.Cep is not { Length: 8 } || !address.Cep.All(char.IsAsciiDigit) ||
            !Text(address.Street, 200) || !Text(address.Number, 30) || address.Complement?.Trim().Length > 100 ||
            !Text(address.Neighborhood, 100) || !Text(address.City, 100) || address.State is not { Length: 2 } || !States.Contains(address.State.ToUpperInvariant()) ||
            !Text(serviceId, 80) || key is not { Length: >= 16 and <= 100 } || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new ArgumentException("Dados do pedido inválidos.");
        address = address with { Street = address.Street.Trim(), Number = address.Number.Trim(), Complement = address.Complement?.Trim(), Neighborhood = address.Neighborhood.Trim(), City = address.City.Trim(), State = address.State.ToUpperInvariant() };
        serviceId = serviceId.Trim();
        var request = reviewedItems is null && reviewedShippingPrice is null ? JsonSerializer.Serialize(new { userId, address, serviceId }) : JsonSerializer.Serialize(new { userId, address, serviceId, reviewedItems, reviewedShippingPrice });
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request)));

        // Fase 1: validações e cotação externa de frete fora da transação para não prender conexões/locks do banco.
        var priorPre = await db.Orders.AsNoTracking().Where(x => x.IdempotencyKey == key).Select(x => new { x.Id, x.RequestHash }).FirstOrDefaultAsync(ct);
        if (priorPre is not null) return priorPre.RequestHash == hash ? new(ReserveOrderOutcome.Replayed, priorPre.Id) : new(ReserveOrderOutcome.Conflict, null);
        var user = await db.Users.AsNoTracking().Where(x => x.Id == userId).Select(x => new { x.FullName, x.Email, x.PhoneNumber }).SingleOrDefaultAsync(ct);
        if (user is null || !Text(user.FullName, 160) || !Text(user.PhoneNumber, 30) || !MailAddress.TryCreate(user.Email, out var email) || email.Address != user.Email || user.Email!.Length > 254)
            throw new ArgumentException("Dados da conta incompletos.");
        var cartPre = await db.Carts.AsNoTracking().Include(x => x.Items).SingleOrDefaultAsync(x => x.UserId == userId && x.ExpiresAt > DateTimeOffset.UtcNow, ct);
        if (cartPre is null || cartPre.Items.Count == 0) return new(ReserveOrderOutcome.EmptyCart, null);
        if (reviewedItems is not null && !CartMatchesReview(cartPre.Items, reviewedItems))
            return new(ReserveOrderOutcome.Conflict, null);
        var preIds = cartPre.Items.Select(x => x.ProductId).Order().ToArray();
        var preProducts = await db.Products.AsNoTracking().Where(x => preIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        if (!ProductsValidForCart(cartPre.Items, preProducts))
            return new(ReserveOrderOutcome.Conflict, null);
        var shippingProducts = cartPre.Items.Select(i => { var p = preProducts[i.ProductId]; return new ShippingProduct(p.Sku, p.WidthCm!.Value, p.HeightCm!.Value, p.LengthCm!.Value, p.WeightKg!.Value, p.Price, i.Quantity); }).ToArray();
        var options = await shipping.QuoteAsync(address.Cep, shippingProducts, ct);
        var matches = options.Where(x => x.ServiceId == serviceId).ToArray();
        if (matches.Length != 1 || !Text(matches[0].Name, 200) || matches[0].Price < 0 || matches[0].Price > 9999999999.99m || decimal.Round(matches[0].Price, 2) != matches[0].Price || matches[0].DeliveryDays < 0)
            return new(ReserveOrderOutcome.Conflict, null);
        var selected = matches[0];
        if (reviewedShippingPrice is not null && selected.Price != reviewedShippingPrice) return new(ReserveOrderOutcome.Conflict, null);

        // Fase 2: transação curta apenas para lock, revalidação de consistência e persistência atômica.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({userId.ToString()}, 0))", ct);
        var prior = await db.Orders.AsNoTracking().Where(x => x.IdempotencyKey == key).Select(x => new { x.Id, x.RequestHash }).FirstOrDefaultAsync(ct);
        if (prior is not null) return prior.RequestHash == hash ? new(ReserveOrderOutcome.Replayed, prior.Id) : new(ReserveOrderOutcome.Conflict, null);
        var cart = await db.Carts.Include(x => x.Items).SingleOrDefaultAsync(x => x.UserId == userId && x.ExpiresAt > DateTimeOffset.UtcNow, ct);
        if (cart is null || cart.Items.Count == 0) return new(ReserveOrderOutcome.EmptyCart, null);
        if (reviewedItems is not null && !CartMatchesReview(cart.Items, reviewedItems))
            return new(ReserveOrderOutcome.Conflict, null);
        var ids = cart.Items.Select(x => x.ProductId).Order().ToArray();
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Products\" WHERE \"Id\" = ANY({ids}) ORDER BY \"Id\" FOR SHARE", ct);
        var products = await db.Products.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        if (!ProductsValidForCart(cart.Items, products))
            return new(ReserveOrderOutcome.Conflict, null);
        // Garante que preço/dimensões usados na cotação externa não mudaram antes do commit.
        if (cart.Items.Count != cartPre.Items.Count || cart.Items.Any(i =>
            !preProducts.TryGetValue(i.ProductId, out var pre) ||
            !cartPre.Items.Any(ci => ci.ProductId == i.ProductId && ci.Quantity == i.Quantity) ||
            products[i.ProductId].Price != pre.Price ||
            products[i.ProductId].WeightKg != pre.WeightKg ||
            products[i.ProductId].HeightCm != pre.HeightCm ||
            products[i.ProductId].WidthCm != pre.WidthCm ||
            products[i.ProductId].LengthCm != pre.LengthCm))
            return new(ReserveOrderOutcome.Conflict, null);
        var total = cart.Items.Sum(i => products[i.ProductId].Price * i.Quantity);
        if (total > 9999999999.99m || total + selected.Price > 9999999999.99m) return new(ReserveOrderOutcome.Conflict, null);
        var order = new Order { CartId = cart.Id, BuyerAccountId = userId, BuyerName = user.FullName.Trim(), BuyerEmail = user.Email!, BuyerPhone = user.PhoneNumber!.Trim(),
            ShippingCep = address.Cep, ShippingStreet = address.Street, ShippingNumber = address.Number, ShippingComplement = address.Complement, ShippingNeighborhood = address.Neighborhood, ShippingCity = address.City, ShippingState = address.State,
            ShippingServiceId = selected.ServiceId, ShippingServiceName = selected.Name.Trim(), ShippingDeliveryDays = selected.DeliveryDays, ShippingTotal = selected.Price, ItemsTotal = total,
            IdempotencyKey = key, RequestHash = hash, Dropshipping = true,
            Items = cart.Items.Select(i => { var p = products[i.ProductId]; return new OrderItem { ProductId = p.Id, Sku = p.Sku, Name = p.Name, Quantity = i.Quantity, UnitPrice = p.Price }; }).ToList() };
        db.Orders.Add(order);
        db.CartItems.RemoveRange(cart.Items);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await tx.RollbackAsync(ct);
            var existing = await db.Orders.AsNoTracking().Where(x => x.IdempotencyKey == key).Select(x => new { x.Id, x.RequestHash }).FirstOrDefaultAsync(ct);
            return existing is not null && existing.RequestHash == hash ? new(ReserveOrderOutcome.Replayed, existing.Id) : new(ReserveOrderOutcome.Conflict, null);
        }
        return new(ReserveOrderOutcome.Created, order.Id);
    }

    private static bool CartMatchesReview(ICollection<CartItem> cartItems, IReadOnlyList<OrderReviewItem> reviewedItems) =>
        reviewedItems.Count == cartItems.Count &&
        reviewedItems.Select(x => x.ProductId).Distinct().Count() == reviewedItems.Count &&
        cartItems.All(i => reviewedItems.Any(r => r.ProductId == i.ProductId && r.Quantity == i.Quantity && r.UnitPrice == i.ReviewedUnitPrice));

    private static bool ProductsValidForCart(ICollection<CartItem> cartItems, Dictionary<Guid, Product> products) =>
        products.Count == cartItems.Select(x => x.ProductId).Distinct().Count() &&
        cartItems.All(i => products.TryGetValue(i.ProductId, out var p) && p.Published && !p.Inactive && i.ReviewedUnitPrice == p.Price && p.Price > 0 && ProductPublicationPolicy.ValidReference(p.PriceSourceReference) && i.Quantity is >= 1 and <= 99 && p.WidthCm is > 0 && p.HeightCm is > 0 && p.LengthCm is > 0 && p.WeightKg is > 0);
}

public sealed record OrderReviewItem(Guid ProductId, int Quantity, decimal UnitPrice);

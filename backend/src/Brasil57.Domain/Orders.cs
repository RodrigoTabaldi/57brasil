namespace Brasil57.Domain;

public enum SupplierStatus { NotRequested, Pending, Confirmed, Unavailable }
public static class SupplierConfirmationPolicy
{
    public static bool CanTransition(SupplierStatus current, SupplierStatus next) =>
        next == SupplierStatus.Pending && current != SupplierStatus.Pending ||
        current == SupplierStatus.Pending && (next == SupplierStatus.Confirmed || next == SupplierStatus.Unavailable);
}
public sealed class SupplierConfirmationEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public SupplierStatus Status { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public required string Details { get; set; }
}
public enum OrderStatus { AwaitingPayment, Paid, Cancelled }

public sealed class Order
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CartId { get; set; }
    public required string IdempotencyKey { get; set; }
    public required string RequestHash { get; set; }
    public required string BuyerEmail { get; set; }
    public Guid? BuyerAccountId { get; set; }
    public string? BuyerName { get; set; }
    public string? BuyerPhone { get; set; }
    public string? ShippingCep { get; set; }
    public string? ShippingStreet { get; set; }
    public string? ShippingNumber { get; set; }
    public string? ShippingComplement { get; set; }
    public string? ShippingNeighborhood { get; set; }
    public string? ShippingCity { get; set; }
    public string? ShippingState { get; set; }
    public string? ShippingAddress { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.AwaitingPayment;
    public SupplierStatus SupplierStatus { get; set; } = SupplierStatus.NotRequested;
    public List<SupplierConfirmationEvent> SupplierEvents { get; set; } = [];
    public decimal ItemsTotal { get; set; }
    public decimal ShippingTotal { get; set; }
    public string? ShippingServiceId { get; set; }
    public string? ShippingServiceName { get; set; }
    public int? ShippingDeliveryDays { get; set; }
    public bool Dropshipping { get; set; }
    public string? ProviderPaymentId { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<OrderItem> Items { get; set; } = [];
}

public sealed class OrderItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public Guid ProductId { get; set; }
    public required string Sku { get; set; }
    public required string Name { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

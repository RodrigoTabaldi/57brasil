using Brasil57.Domain;

namespace Brasil57.UnitTests;

public sealed class ProductPublicationPolicyTests
{
    [Fact]
    public void Each_product_has_its_own_price_identifier_without_setting_a_price()
    {
        var first = new Product { Name = "Primeiro", Slug = "primeiro", Sku = "SKU-1" };
        var second = new Product { Name = "Segundo", Slug = "segundo", Sku = "SKU-2" };
        Assert.NotEqual(Guid.Empty, first.PriceId);
        Assert.NotEqual(first.PriceId, second.PriceId);
        Assert.Equal(0m, first.Price);
        Assert.Null(first.PriceSourceReference);
        Assert.False(ProductPublicationPolicy.CanPublish(first, "marca-real"));
    }
    [Theory]
    [InlineData("0", true)]
    [InlineData("0.01", true)]
    [InlineData("9999999999.99", true)]
    [InlineData("-0.01", false)]
    [InlineData("0.001", false)]
    [InlineData("9999999999.999", false)]
    [InlineData("10000000000", false)]
    public void Prices_must_fit_reais_and_centavos(string amount, bool valid)
    {
        var price = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(valid, ProductPublicationPolicy.ValidPrice(price));
    }
    [Theory]
    [InlineData(0, "marca-real", 1, 1, 1, 1)]
    [InlineData(10, "marca-a-confirmar", 1, 1, 1, 1)]
    [InlineData(10, "marca-real", 0, 1, 1, 1)]
    [InlineData(10, "marca-real", 1, 0, 1, 1)]
    [InlineData(10, "marca-real", 1, 1, 0, 1)]
    [InlineData(10, "marca-real", 1, 1, 1, 0)]
    public void Sale_publication_requires_complete_verified_fields(decimal price, string brandSlug,
        decimal weight, decimal height, decimal width, decimal length)
    {
        var product = Product(price, weight, height, width, length);
        Assert.False(ProductPublicationPolicy.CanPublish(product, brandSlug));
    }

    [Fact]
    public void Complete_product_can_be_published()
    {
        Assert.True(ProductPublicationPolicy.CanPublish(Product(10, 1, 1, 1, 1), "marca-real"));
    }

    [Theory]
    [InlineData(null, "Nota fiscal 123", "Catálogo fabricante 5")]
    [InlineData("Tabela preço 4", "Nota fiscal 123", null)]
    public void Publication_requires_document_references(string? priceSource, string? stockSource, string? compatibilitySource)
    {
        var product = Product(10, 1, 1, 1, 1);
        product.VehicleFamilies = ["carro"];
        product.PriceSourceReference = priceSource;
        product.StockSourceReference = stockSource;
        product.CompatibilitySourceReference = compatibilitySource;
        Assert.False(ProductPublicationPolicy.CanPublish(product, "marca-real"));
    }

    [Fact]
    public void Publication_does_not_require_own_stock_reference()
    {
        var product = Product(10, 1, 1, 1, 1);
        product.StockSourceReference = null;
        Assert.True(ProductPublicationPolicy.CanPublish(product, "marca-real"));
    }

    [Fact]
    public void Vehicle_application_requires_document_reference_even_without_vehicle_family()
    {
        Assert.False(ProductPublicationPolicy.CanPublish(Product(10, 1, 1, 1, 1), "marca-real", hasApplications: true));
    }

    private static Product Product(decimal price, decimal weight, decimal height, decimal width, decimal length) =>
        new() { Name = "Produto", Slug = "produto", Sku = "SKU", Price = price,
            PriceSourceReference = "Tabela preço 4", StockSourceReference = "Nota fiscal 123",
            WeightKg = weight, HeightCm = height, WidthCm = width, LengthCm = length };
}

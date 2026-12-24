using System.Net;
using System.Text;
using Brasil57.Application;
using Brasil57.Infrastructure;
namespace Brasil57.UnitTests;
public class MelhorEnvioShippingProviderTests
{
    [Fact]
    public async Task UsesRealCustomQuoteAndSendsCatalogMeasurements()
    {
        HttpRequestMessage? captured = null;
        string? body = null;
        var client = new HttpClient(new Handler(async request => {
            captured = request;
            body = await request.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[{\"id\":1,\"name\":\"Expresso\",\"price\":\"25.00\",\"custom_price\":\"29.90\",\"delivery_time\":3,\"custom_delivery_time\":4}]", Encoding.UTF8, "application/json") };
        }));
        var provider = new MelhorEnvioShippingProvider(client, "test-token", "01001000", "57Brasil (teste@example.com)", true);
        var options = await provider.QuoteAsync("20040002", [new ShippingProduct("SKU-1", 10, 20, 30, 1.5m, 100m, 2)], CancellationToken.None);
        Assert.Single(options);
        Assert.Equal(29.90m, options[0].Price);
        Assert.Equal(4, options[0].DeliveryDays);
        Assert.Equal("1", options[0].ServiceId);
        Assert.Equal("sandbox.melhorenvio.com.br", captured!.RequestUri!.Host);
        Assert.Equal("Bearer", captured.Headers.Authorization!.Scheme);
        Assert.Contains("\"postal_code\":\"20040002\"", body);
        Assert.Contains("\"weight\":1.5", body);
        Assert.Contains("\"quantity\":2", body);
    }
    [Fact]
    public async Task IgnoresMalformedOptionsWithoutDiscardingValidQuotes()
    {
        var client = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent("[{\"id\":2,\"name\":null,\"custom_price\":\"10.00\",\"custom_delivery_time\":2},{\"id\":3,\"name\":\"Inválida\",\"custom_price\":\"10.00\",\"custom_delivery_time\":\"2\"},{\"id\":4,\"name\":\"Válida\",\"custom_price\":\"12.00\",\"custom_delivery_time\":3}]", Encoding.UTF8, "application/json")
        })));
        var provider = new MelhorEnvioShippingProvider(client, "test-token", "01001000", "57Brasil (teste@example.com)", true);
        var options = await provider.QuoteAsync("20040002", [new ShippingProduct("SKU", 1, 1, 1, 1, 10, 1)], CancellationToken.None);
        Assert.Equal("4", Assert.Single(options).ServiceId);
    }
    [Fact]
    public async Task RejectsErroredServicesAndInvalidMoneyValues()
    {
        var client = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent("[{\"id\":1,\"name\":\"Indisponível\",\"error\":\"Serviço indisponível\",\"custom_price\":\"0.00\",\"custom_delivery_time\":0},{\"id\":2,\"name\":\"Inválido\",\"custom_price\":\"1,234\",\"custom_delivery_time\":1},{\"id\":3,\"name\":\"Inválido\",\"custom_price\":\"10.999\",\"custom_delivery_time\":1},{\"id\":4,\"name\":\"Disponível\",\"custom_price\":\"29.90\",\"custom_delivery_time\":4}]", Encoding.UTF8, "application/json")
        })));
        var provider = new MelhorEnvioShippingProvider(client, "test-token", "01001000", "57Brasil (teste@example.com)", true);
        var options = await provider.QuoteAsync("20040002", [new ShippingProduct("SKU", 1, 1, 1, 1, 10, 1)], CancellationToken.None);
        Assert.Equal("4", Assert.Single(options).ServiceId);
    }
    [Fact]
    public async Task SendsEachProductWithItsQuantityValueAndDimensions()
    {
        string? body = null;
        var client = new HttpClient(new Handler(async request => {
            body = await request.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]", Encoding.UTF8, "application/json") };
        }));
        var provider = new MelhorEnvioShippingProvider(client, "test-token", "01001000", "57Brasil (teste@example.com)", true);
        await provider.QuoteAsync("20040002", [new ShippingProduct("A", 10, 20, 30, 1.5m, 100m, 2), new ShippingProduct("B", 11, 21, 31, 2m, 25m, 3)], CancellationToken.None);
        using var json = System.Text.Json.JsonDocument.Parse(body!);
        var items = json.RootElement.GetProperty("products");
        Assert.Equal(2, items.GetArrayLength());
        Assert.Equal(2, items[0].GetProperty("quantity").GetInt32());
        Assert.Equal(100m, items[0].GetProperty("insurance_value").GetDecimal());
        Assert.Equal(3, items[1].GetProperty("quantity").GetInt32());
        Assert.Equal(25m, items[1].GetProperty("insurance_value").GetDecimal());
        Assert.Equal(31m, items[1].GetProperty("length").GetDecimal());
        Assert.Equal(2m, items[1].GetProperty("weight").GetDecimal());
    }
    [Fact]
    public async Task UnsuccessfulProviderResponseDoesNotReturnFreeShipping()
    {
        var client = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))));
        var provider = new MelhorEnvioShippingProvider(client, "test-token", "01001000", "57Brasil (teste@example.com)", true);
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.QuoteAsync("20040002", [new ShippingProduct("A", 1, 1, 1, 1, 10, 1)], CancellationToken.None));
    }
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
    }
}

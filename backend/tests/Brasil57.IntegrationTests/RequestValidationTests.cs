using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Brasil57.IntegrationTests;

public sealed class RequestValidationTests
{
    [Fact]
    public async Task Internal_rate_limit_requires_the_configured_secret()
    {
        const string token = "internal-verification-token-32-characters";
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseEnvironment("Development");
            builder.UseSetting("InternalRequests:Token", token);
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), $"brasil57-rate-{Guid.NewGuid():N}"));
        });
        using var client = factory.CreateClient();
        for (var i = 0; i < 120; i++) Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        using var forged = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        forged.Headers.Add("X-Brasil57-Internal", "not-the-secret");
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.SendAsync(forged)).StatusCode);
        using var trusted = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        trusted.Headers.Add("X-Brasil57-Internal", token);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(trusted)).StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/vehicles/models")]
    [InlineData("/api/v1/vehicles/versions")]
    [InlineData("/api/v1/vehicles/models?makeId=invalid")]
    [InlineData("/api/v1/vehicles/versions?modelId=invalid")]
    public async Task Invalid_query_parameters_return_bad_request(string path)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path)).StatusCode);
    }
}

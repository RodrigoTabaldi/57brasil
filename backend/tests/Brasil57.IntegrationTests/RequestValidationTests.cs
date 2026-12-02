using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Brasil57.IntegrationTests;

public sealed class RequestValidationTests
{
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

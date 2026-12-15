using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ServiceDesk.Api.Tests;

public class NoApiKeyFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:ServiceDesk", "Host=localhost;Database=unused");   // no ApiKey on purpose
    }
}

public class ApiKeyNotConfiguredTests(NoApiKeyFactory factory) : IClassFixture<NoApiKeyFactory>
{
    [Fact]
    public async Task Server_without_an_api_key_refuses_every_call_with_500()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", "anything");
        var response = await client.GetAsync("/api/customers");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }
}

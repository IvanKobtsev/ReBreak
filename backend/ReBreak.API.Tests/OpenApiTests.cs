using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ReBreak.API.Tests;

public sealed class OpenApiTests
{
    [Fact]
    public async Task Development_exposes_the_authentication_endpoints_and_swagger_ui()
    {
        using var factory = new AuthApiFactory();
        using var client = factory.CreateClient();

        using var document = JsonDocument.Parse(
            await client.GetStringAsync("/swagger/v1/swagger.json"));
        var root = document.RootElement;
        Assert.Equal("ReBreak API", root.GetProperty("info").GetProperty("title").GetString());
        var paths = root.GetProperty("paths");
        Assert.True(paths.GetProperty("/api/auth/register").TryGetProperty("post", out _));
        Assert.True(paths.GetProperty("/api/auth/login").TryGetProperty("post", out _));
        Assert.True(paths.GetProperty("/api/auth/me").TryGetProperty("get", out _));
        Assert.True(paths.GetProperty("/api/auth/confirm-email").TryGetProperty("post", out _));
        Assert.True(paths.GetProperty("/api/auth/reset-password/confirm").TryGetProperty("post", out _));
        Assert.True(paths.GetProperty("/api/auth/csrf").GetProperty("get").GetProperty("responses")
            .GetProperty("200").GetProperty("content").TryGetProperty("application/json", out _));
        var login = paths.GetProperty("/api/auth/login").GetProperty("post");
        var csrfHeader = Assert.Single(login.GetProperty("parameters").EnumerateArray(),
            parameter => parameter.GetProperty("name").GetString() == "X-CSRF-TOKEN");
        Assert.True(csrfHeader.GetProperty("required").GetBoolean());
        Assert.True(login.GetProperty("requestBody").GetProperty("content").TryGetProperty("application/json", out _));
        Assert.True(login.GetProperty("responses").GetProperty("200").GetProperty("content")
            .TryGetProperty("application/json", out _));
        var confirmation = paths.GetProperty("/api/auth/confirm-email").GetProperty("post");
        var confirmationContent = confirmation.GetProperty("requestBody").GetProperty("content");
        Assert.True(confirmationContent.TryGetProperty("application/x-www-form-urlencoded", out _),
            confirmationContent.GetRawText());
        var reset = paths.GetProperty("/api/auth/reset-password/confirm").GetProperty("post");
        Assert.True(reset.GetProperty("requestBody").GetProperty("content")
            .TryGetProperty("application/x-www-form-urlencoded", out _));

        var ui = await client.GetAsync("/swagger");
        Assert.Equal(HttpStatusCode.OK, ui.StatusCode);
        Assert.Contains("text/html", ui.Content.Headers.ContentType!.ToString());
    }

    [Fact]
    public async Task Production_does_not_expose_swagger()
    {
        using var factory = new AuthApiFactory();
        using var production = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = production.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/swagger/v1/swagger.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/swagger")).StatusCode);
    }
}

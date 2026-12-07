using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.Mvc.Testing;
using ReBreak.API.Features.Auth;
using Xunit;

namespace ReBreak.API.Tests;

public sealed class AuthEndpointTests
{
    [Fact]
    public async Task Registration_requires_confirmation_and_uses_cookie_session()
    {
        using var factory = new AuthApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            AllowAutoRedirect = false
        });

        var csrf = await GetCsrfTokenAsync(client);
        var registration = await PostJsonAsync(client, "/api/auth/register", csrf, new
        {
            email = "user@example.test",
            password = "Passw0rd!Long"
        });
        Assert.Equal(HttpStatusCode.Accepted, registration.StatusCode);

        var unconfirmedLogin = await PostJsonAsync(client, "/api/auth/login", csrf, new
        {
            email = "user@example.test",
            password = "Passw0rd!Long"
        });
        Assert.Equal(HttpStatusCode.Forbidden, unconfirmedLogin.StatusCode);

        var confirmation = GetLinkValues(factory.LinkDelivery.ConfirmationLinks.Single());
        var confirmed = await PostFormAsync(client, "/api/auth/confirm-email", csrf, confirmation);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);

        csrf = await GetCsrfTokenAsync(client);
        var login = await PostJsonAsync(client, "/api/auth/login", csrf, new
        {
            email = "user@example.test",
            password = "Passw0rd!Long"
        });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var currentUser = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, currentUser.StatusCode);
        Assert.Equal("user@example.test", (await currentUser.Content.ReadFromJsonAsync<CurrentUserResponse>())!.Email);

        csrf = await GetCsrfTokenAsync(client);
        var logout = await PostJsonAsync(client, "/api/auth/logout", csrf, new { });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Password_reset_changes_the_password()
    {
        using var factory = new AuthApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            AllowAutoRedirect = false
        });

        var csrf = await GetCsrfTokenAsync(client);
        await PostJsonAsync(client, "/api/auth/register", csrf, new
        {
            email = "reset@example.test",
            password = "Passw0rd!Long"
        });
        var confirmation = GetLinkValues(factory.LinkDelivery.ConfirmationLinks.Single());
        await PostFormAsync(client, "/api/auth/confirm-email", csrf, confirmation);

        csrf = await GetCsrfTokenAsync(client);
        var resetRequest = await PostJsonAsync(client, "/api/auth/password-reset", csrf, new
        {
            email = "reset@example.test"
        });
        Assert.Equal(HttpStatusCode.Accepted, resetRequest.StatusCode);

        var reset = GetLinkValues(factory.LinkDelivery.PasswordResetLinks.Single());
        reset["password"] = "N3wPassword!Long";
        var resetResponse = await PostFormAsync(client, "/api/auth/reset-password/confirm", csrf, reset);
        Assert.Equal(HttpStatusCode.OK, resetResponse.StatusCode);

        csrf = await GetCsrfTokenAsync(client);
        var oldPassword = await PostJsonAsync(client, "/api/auth/login", csrf, new
        {
            email = "reset@example.test",
            password = "Passw0rd!Long"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);

        csrf = await GetCsrfTokenAsync(client);
        var newPassword = await PostJsonAsync(client, "/api/auth/login", csrf, new
        {
            email = "reset@example.test",
            password = "N3wPassword!Long"
        });
        Assert.Equal(HttpStatusCode.OK, newPassword.StatusCode);
    }

    [Fact]
    public async Task State_changing_requests_require_antiforgery_tokens()
    {
        using var factory = new AuthApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = "csrf@example.test",
            password = "Passw0rd!Long"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(factory.LinkDelivery.ConfirmationLinks);
    }

    private static async Task<string> GetCsrfTokenAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<CsrfTokenResponse>("/api/auth/csrf");
        return response!.RequestToken;
    }

    private static async Task<HttpResponseMessage> PostJsonAsync(
        HttpClient client,
        string path,
        string csrfToken,
        object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("X-CSRF-TOKEN", csrfToken);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client,
        string path,
        string csrfToken,
        Dictionary<string, string> values)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent(values)
        };
        request.Headers.Add("X-CSRF-TOKEN", csrfToken);
        return await client.SendAsync(request);
    }

    private static Dictionary<string, string> GetLinkValues(string link)
    {
        var fragment = new Uri(link).Fragment.TrimStart('#');
        return QueryHelpers.ParseQuery(fragment)
            .ToDictionary(pair => pair.Key, pair => pair.Value.ToString());
    }
}

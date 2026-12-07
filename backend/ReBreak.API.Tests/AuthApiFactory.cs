using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ReBreak.API.Data;
using ReBreak.API.Features.Auth;

namespace ReBreak.API.Tests;

public sealed class AuthApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"auth-test-{Guid.NewGuid():N}";

    public TestAuthLinkDelivery LinkDelivery { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Auth"] = "Host=localhost;Database=rebreak_test",
                ["Auth:PublicBaseUrl"] = "http://localhost"
            });
        });
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<AuthDbContext>>();
            services.RemoveAll<DbContextOptions<AuthDbContext>>();
            services.RemoveAll<AuthDbContext>();
            services.AddDbContext<AuthDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));

            services.RemoveAll<IAuthLinkDelivery>();
            services.AddSingleton(LinkDelivery);
            services.AddSingleton<IAuthLinkDelivery>(provider =>
                provider.GetRequiredService<TestAuthLinkDelivery>());
        });
    }
}

public sealed class TestAuthLinkDelivery : IAuthLinkDelivery
{
    public bool IsAvailable => true;
    public List<string> ConfirmationLinks { get; } = [];
    public List<string> PasswordResetLinks { get; } = [];

    public Task SendConfirmationLinkAsync(string email, string link, CancellationToken cancellationToken)
    {
        ConfirmationLinks.Add(link);
        return Task.CompletedTask;
    }

    public Task SendPasswordResetLinkAsync(string email, string link, CancellationToken cancellationToken)
    {
        PasswordResetLinks.Add(link);
        return Task.CompletedTask;
    }
}

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NJsonSchema;
using NSwag;
using ReBreak.API.Data;
using ReBreak.API.Features.Auth;
using ReBreak.API.Features.Users;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApiDocument(options =>
{
    options.Title = "ReBreak API";
    options.Version = "v1";
    options.PostProcess = document =>
    {
        string[] csrfProtectedPaths =
        [
            "/api/auth/register", "/api/auth/login", "/api/auth/logout",
            "/api/auth/password-reset", "/api/auth/confirm-email", "/api/auth/reset-password/confirm"
        ];
        foreach (var (path, operations) in document.Paths)
        {
            if (!csrfProtectedPaths.Contains(path, StringComparer.OrdinalIgnoreCase)
                || !operations.TryGetValue(OpenApiOperationMethod.Post, out var operation))
            {
                continue;
            }

            var formEndpoint = path.Equals("/api/auth/confirm-email", StringComparison.OrdinalIgnoreCase)
                || path.Equals("/api/auth/reset-password/confirm", StringComparison.OrdinalIgnoreCase);
            if (formEndpoint && operation.RequestBody?.Content.TryGetValue("application/json", out var formContent) == true)
            {
                operation.RequestBody.Content.Remove("application/json");
                operation.RequestBody.Content.Add("application/x-www-form-urlencoded", formContent);
            }

            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "X-CSRF-TOKEN",
                Kind = OpenApiParameterKind.Header,
                IsRequired = !formEndpoint,
                Type = JsonObjectType.String,
                Description = "Token from GET /api/auth/csrf. Form submissions may instead use __RequestVerificationToken."
            });
        }
    };
});

builder.Services.AddDbContext<AuthDbContext>((serviceProvider, options) =>
{
    var connectionString = serviceProvider.GetRequiredService<IConfiguration>()
        .GetConnectionString("Auth");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException(
            "Configure the auth database connection with ConnectionStrings__Auth.");
    }

    options.UseNpgsql(connectionString);
});

builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedEmail = true;
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 12;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<AuthDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();
builder.Services.AddScoped<UserService>();

builder.Services
    .AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "ReBreak.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "ReBreak.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<IAuthLinkDelivery, DevelopmentAuthLinkDelivery>();
}
else
{
    builder.Services.AddSingleton<IAuthLinkDelivery, UnavailableAuthLinkDelivery>();
}

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseOpenApi();
    app.UseSwaggerUi();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapAuthEndpoints();

app.Run();

public partial class Program { }
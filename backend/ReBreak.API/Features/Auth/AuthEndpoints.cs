using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using ReBreak.API.Features.Users;

namespace ReBreak.API.Features.Auth;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup("/api/auth");

        auth.MapGet("/csrf", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            return Results.Ok(new CsrfTokenResponse(tokens.RequestToken!));
        }).Produces<CsrfTokenResponse>();

        auth.MapPost("/register", RegisterAsync)
            .AddEndpointFilter(ValidateAntiforgeryAsync)
            .Produces(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        auth.MapPost("/login", LoginAsync)
            .AddEndpointFilter(ValidateAntiforgeryAsync)
            .Produces<CurrentUserResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status423Locked)
            .ProducesValidationProblem();
        auth.MapPost("/logout", LogoutAsync)
            .AddEndpointFilter(ValidateAntiforgeryAsync)
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized);

        auth.MapGet("/me", async (UserService users, HttpContext context) =>
        {
            var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId is null)
            {
                return Results.Unauthorized();
            }

            var user = await users.FindByIdAsync(userId);
            return user is null
                ? Results.NotFound()
                : Results.Ok(new CurrentUserResponse(user.Id!, user.Email!));
        })
            .RequireAuthorization()
            .Produces<CurrentUserResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        auth.MapPost("/password-reset", RequestPasswordResetAsync)
            .AddEndpointFilter(ValidateAntiforgeryAsync)
            .Produces(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        auth.MapGet("/confirm-email", (HttpContext context, IAntiforgery antiforgery) =>
            ActionPage("Confirm email", "Confirm your email address.", "/api/auth/confirm-email",
                ["userId", "code"], antiforgery.GetAndStoreTokens(context).RequestToken!, context))
            .Produces<string>(contentType: "text/html");
        auth.MapPost("/confirm-email", ConfirmEmailAsync)
            .AddEndpointFilter(ValidateAntiforgeryAsync)
            .Accepts<ConfirmEmailForm>("application/x-www-form-urlencoded")
            .Produces<string>(contentType: "text/html");
        auth.MapGet("/reset-password", (HttpContext context, IAntiforgery antiforgery) =>
            ActionPage("Reset password", "Choose a new password.", "/api/auth/reset-password/confirm",
                ["email", "code"], antiforgery.GetAndStoreTokens(context).RequestToken!, context, password: true))
            .Produces<string>(contentType: "text/html");
        auth.MapPost("/reset-password/confirm", ResetPasswordAsync)
            .AddEndpointFilter(ValidateAntiforgeryAsync)
            .Accepts<ResetPasswordForm>("application/x-www-form-urlencoded")
            .Produces<string>(contentType: "text/html");

        return endpoints;
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        UserManager<ApplicationUser> userManager,
        IAuthLinkDelivery linkDelivery,
        IConfiguration configuration,
        HttpContext context)
    {
        var validation = Validate(request);
        if (validation.Count > 0)
        {
            return Results.ValidationProblem(validation);
        }

        if (!linkDelivery.IsAvailable)
        {
            return EmailDeliveryUnavailable();
        }

        var user = new ApplicationUser { UserName = request.Email, Email = request.Email };
        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
            {
                return Results.Accepted();
            }

            return IdentityErrors(result.Errors);
        }

        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var link = BuildActionLink(configuration, "/api/auth/confirm-email",
            ("userId", user.Id!), ("code", token));
        await linkDelivery.SendConfirmationLinkAsync(user.Email!, link, context.RequestAborted);

        return Results.Accepted();
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        SignInManager<ApplicationUser> signInManager)
    {
        var validation = Validate(request);
        if (validation.Count > 0)
        {
            return Results.ValidationProblem(validation);
        }

        var result = await signInManager.PasswordSignInAsync(
            request.Email, request.Password, request.RememberMe, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            var user = await signInManager.UserManager.FindByEmailAsync(request.Email);
            return Results.Ok(new CurrentUserResponse(user!.Id!, user.Email!));
        }

        if (result.IsLockedOut)
        {
            return Results.Problem(
                title: "Account temporarily locked",
                statusCode: StatusCodes.Status423Locked);
        }

        if (result.IsNotAllowed)
        {
            return Results.Problem(
                title: "Email confirmation is required before signing in.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        return Results.Unauthorized();
    }

    private static async Task<IResult> LogoutAsync(SignInManager<ApplicationUser> signInManager)
    {
        await signInManager.SignOutAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> RequestPasswordResetAsync(
        PasswordResetRequest request,
        UserManager<ApplicationUser> userManager,
        IAuthLinkDelivery linkDelivery,
        IConfiguration configuration,
        HttpContext context)
    {
        var validation = Validate(request);
        if (validation.Count > 0)
        {
            return Results.ValidationProblem(validation);
        }

        if (!linkDelivery.IsAvailable)
        {
            return EmailDeliveryUnavailable();
        }

        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is not null)
        {
            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            var link = BuildActionLink(configuration, "/api/auth/reset-password",
                ("email", user.Email!), ("code", token));
            await linkDelivery.SendPasswordResetLinkAsync(user.Email!, link, context.RequestAborted);
        }

        return Results.Accepted();
    }

    private static async Task<IResult> ConfirmEmailAsync(
        HttpRequest request,
        UserManager<ApplicationUser> userManager)
    {
        var form = await request.ReadFormAsync();
        var user = await userManager.FindByIdAsync(form["userId"].ToString());
        if (user is null)
        {
            return ActionResultPage("Email confirmation failed.");
        }

        var result = await userManager.ConfirmEmailAsync(user, form["code"].ToString());
        return ActionResultPage(result.Succeeded
            ? "Your email has been confirmed. You can now sign in."
            : "Email confirmation failed. The link may have expired.");
    }

    private static async Task<IResult> ResetPasswordAsync(
        HttpRequest request,
        UserManager<ApplicationUser> userManager)
    {
        var form = await request.ReadFormAsync();
        var email = form["email"].ToString();
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            return ActionResultPage("Password reset failed. Request a new reset link.");
        }

        var result = await userManager.ResetPasswordAsync(
            user, form["code"].ToString(), form["password"].ToString());
        return ActionResultPage(result.Succeeded
            ? "Your password has been reset. You can now sign in."
            : "Password reset failed. The link may have expired or the password does not meet requirements.");
    }

    private static ValueTask<object?> ValidateAntiforgeryAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        return ValidateAntiforgeryCoreAsync(context, next);
    }

    private static async ValueTask<object?> ValidateAntiforgeryCoreAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
        if (!await antiforgery.IsRequestValidAsync(context.HttpContext))
        {
            return Results.BadRequest(new { error = "A valid CSRF token is required." });
        }

        return await next(context);
    }

    private static Dictionary<string, string[]> Validate(object request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);

        return results
            .SelectMany(result => result.MemberNames.DefaultIfEmpty(string.Empty)
                .Select(member => (member, error: result.ErrorMessage ?? "Invalid value.")))
            .GroupBy(item => item.member)
            .ToDictionary(group => group.Key, group => group.Select(item => item.error).ToArray());
    }

    private static IResult IdentityErrors(IEnumerable<IdentityError> errors) =>
        Results.ValidationProblem(errors
            .GroupBy(error => error.Code)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray()));

    private static IResult EmailDeliveryUnavailable() =>
        Results.Problem(
            title: "Email delivery is not configured for this environment.",
            statusCode: StatusCodes.Status503ServiceUnavailable);

    private static string BuildActionLink(
        IConfiguration configuration,
        string path,
        params (string Key, string Value)[] values)
    {
        var baseUrl = configuration["Auth:PublicBaseUrl"];
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var publicUri)
            || publicUri.Scheme is not ("http" or "https")
            || !string.IsNullOrEmpty(publicUri.UserInfo)
            || publicUri.AbsolutePath != "/"
            || !string.IsNullOrEmpty(publicUri.Query)
            || !string.IsNullOrEmpty(publicUri.Fragment))
        {
            throw new InvalidOperationException(
                "Configure Auth:PublicBaseUrl with an HTTP(S) API origin without a path, query, or fragment.");
        }

        var fragment = string.Join("&", values.Select(value =>
            $"{Uri.EscapeDataString(value.Key)}={Uri.EscapeDataString(value.Value)}"));
        return $"{publicUri.GetLeftPart(UriPartial.Authority)}{path}#{fragment}";
    }

    private static IResult ActionPage(
        string title,
        string instructions,
        string action,
        string[] fields,
        string requestToken,
        HttpContext context,
        bool password = false)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";

        var hiddenFields = string.Join(Environment.NewLine, fields.Select(field =>
            $"<input type=\"hidden\" name=\"{HtmlEncoder.Default.Encode(field)}\">"));
        var requestTokenField =
            $"<input type=\"hidden\" name=\"__RequestVerificationToken\" value=\"{HtmlEncoder.Default.Encode(requestToken)}\">";
        var passwordFields = password
            ? """
              <label>New password <input type="password" name="password" minlength="12" required autocomplete="new-password"></label>
              <button type="submit">Reset password</button>
              """
            : "<button type=\"submit\">Confirm email</button>";
        var html = $$"""
            <!doctype html>
            <html lang="en">
            <head><meta charset="utf-8"><meta name="referrer" content="no-referrer"><title>{{HtmlEncoder.Default.Encode(title)}}</title></head>
            <body>
              <h1>{{HtmlEncoder.Default.Encode(title)}}</h1>
              <p>{{HtmlEncoder.Default.Encode(instructions)}}</p>
              <form method="post" action="{{HtmlEncoder.Default.Encode(action)}}">
                {{requestTokenField}}
                {{hiddenFields}}
                {{passwordFields}}
              </form>
              <script>
                const values = new URLSearchParams(location.hash.slice(1));
                for (const input of document.querySelectorAll('input[type="hidden"]')) {
                  if (values.has(input.name)) input.value = values.get(input.name);
                }
              </script>
            </body>
            </html>
            """;

        return Results.Content(html, "text/html; charset=utf-8");
    }

    private static IResult ActionResultPage(string message) =>
        Results.Content(
            $"<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>Authentication</title><body><p>{HtmlEncoder.Default.Encode(message)}</p></body></html>",
            "text/html; charset=utf-8");
}

public sealed record CsrfTokenResponse(string RequestToken);

public sealed record CurrentUserResponse(string Id, string Email);

public sealed class RegisterRequest
{
    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;

    [Required, MinLength(12)]
    public string Password { get; init; } = string.Empty;
}

public sealed class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;

    [Required]
    public string Password { get; init; } = string.Empty;

    public bool RememberMe { get; init; }
}

public sealed class PasswordResetRequest
{
    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;
}

public sealed class ConfirmEmailForm
{
    public string UserId { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
}

public sealed class ResetPasswordForm
{
    public string Email { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
}

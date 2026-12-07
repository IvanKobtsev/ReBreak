namespace ReBreak.API.Features.Auth;

public interface IAuthLinkDelivery
{
    bool IsAvailable { get; }

    Task SendConfirmationLinkAsync(string email, string link, CancellationToken cancellationToken);

    Task SendPasswordResetLinkAsync(string email, string link, CancellationToken cancellationToken);
}

public sealed class DevelopmentAuthLinkDelivery(ILogger<DevelopmentAuthLinkDelivery> logger)
    : IAuthLinkDelivery
{
    public bool IsAvailable => true;

    public Task SendConfirmationLinkAsync(string email, string link, CancellationToken cancellationToken)
    {
        logger.LogInformation("Development email confirmation link for {Email}: {Link}", email, link);
        return Task.CompletedTask;
    }

    public Task SendPasswordResetLinkAsync(string email, string link, CancellationToken cancellationToken)
    {
        logger.LogInformation("Development password reset link for {Email}: {Link}", email, link);
        return Task.CompletedTask;
    }
}

public sealed class UnavailableAuthLinkDelivery : IAuthLinkDelivery
{
    public bool IsAvailable => false;

    public Task SendConfirmationLinkAsync(string email, string link, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No production email delivery provider is configured.");

    public Task SendPasswordResetLinkAsync(string email, string link, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No production email delivery provider is configured.");
}

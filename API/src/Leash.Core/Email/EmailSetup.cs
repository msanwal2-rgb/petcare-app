using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Leash.Core.Email;

/// <summary>
/// Which mailer runs (GDPR_PLAN.md G11).
///
/// <list type="bullet">
/// <item><c>Email:ResendApiKey</c> set — real delivery through Resend.</item>
/// <item>No key, in Development — <see cref="LogMailer"/>, which logs the
/// recipient and subject only.</item>
/// <item>No key, anywhere else — <b>the API refuses to start</b>, as it does
/// with <c>Payments:Provider=stripe</c> and no key. A server that silently
/// sends nothing loses every verification, reset and renewal email; one that
/// silently logs them would put working sign-in links in a log.</item>
/// <item><c>Email:Provider=none</c> — the explicit way to run without email
/// outside Development (a review server): nothing is sent, and the log
/// mailer records the recipient and subject only.</item>
/// </list>
/// </summary>
public static class EmailSetup
{
    public const string Resend = "resend";
    public const string None = "none";

    public static IServiceCollection AddLeashEmail(
        this IServiceCollection services, IConfiguration config, string environmentName)
    {
        if (Choose(config, environmentName) == Resend)
            services.AddHttpClient<IMailer, ResendMailer>();
        else
            services.AddSingleton<IMailer, LogMailer>();
        return services;
    }

    /// <summary><see cref="Resend"/> or <see cref="None"/>; throws when the configuration is unsafe.</summary>
    public static string Choose(IConfiguration config, string environmentName)
    {
        var provider = (config["Email:Provider"] ?? "").Trim().ToLowerInvariant();
        var hasKey = !string.IsNullOrWhiteSpace(config["Email:ResendApiKey"]);
        var development = environmentName == Environments.Development;

        return provider switch
        {
            "" when hasKey => Resend,
            "" when development => None,
            "" => throw new InvalidOperationException(
                "Email:ResendApiKey is not set. Outside Development the API will not start without " +
                "a real mailer. Set the key, or set Email:Provider=none to run with no email at all " +
                "(a review server) — verification, reset and renewal emails are then not sent."),
            Resend when hasKey => Resend,
            Resend => throw new InvalidOperationException(
                "Email:Provider is \"resend\" but Email:ResendApiKey is not set."),
            None => None,
            _ => throw new InvalidOperationException(
                $"Unknown Email:Provider \"{provider}\". Use \"{Resend}\" or \"{None}\"."),
        };
    }
}

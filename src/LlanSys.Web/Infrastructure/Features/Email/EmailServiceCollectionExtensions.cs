using LlanSys.Web.Application.Features.Notifications.Common;
using Microsoft.Extensions.Options;

namespace LlanSys.Web.Infrastructure.Features.Email;

public static class EmailServiceCollectionExtensions
{
    /// <summary>
    /// Registers the email provider named in <c>Email:Provider</c>, validates its settings at startup (the app
    /// refuses to start with a half-configured provider), and starts the outbox worker.
    /// </summary>
    public static IServiceCollection AddEmail(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddOptions<EmailSettings>()
            .Bind(configuration.GetSection(EmailSettings.SectionName))
            .Validate(s => EmailProviders.All.Contains(s.Provider), $"Email:Provider must be one of {string.Join(", ", EmailProviders.All)}.")
            .Validate(
                s => s.Provider != EmailProviders.NoOp || !environment.IsProduction() || s.AllowNoOpInProduction,
                "Email:Provider is NoOp in Production, so no email would be sent. Configure a provider (or set Email:AllowNoOpInProduction).")
            .Validate(
                s => s.Provider == EmailProviders.NoOp || (IsEmail(s.FromAddress) && IsEmail(s.StaffNotificationAddress)),
                "Email:FromAddress and Email:StaffNotificationAddress must be valid addresses.")
            .Validate(
                s => s.Provider != EmailProviders.Smtp || (!string.IsNullOrWhiteSpace(s.Smtp.Host) && s.Smtp.Port > 0),
                "Email:Smtp:Host and Email:Smtp:Port are required for the Smtp provider.")
            .Validate(s => s.Provider != EmailProviders.Resend || !string.IsNullOrWhiteSpace(s.Resend.ApiKey), "Email:Resend:ApiKey is required.")
            .Validate(s => s.Provider != EmailProviders.SendGrid || !string.IsNullOrWhiteSpace(s.SendGrid.ApiKey), "Email:SendGrid:ApiKey is required.")
            .Validate(s => s.Provider != EmailProviders.Brevo || !string.IsNullOrWhiteSpace(s.Brevo.ApiKey), "Email:Brevo:ApiKey is required.")
            .Validate(
                s => s.Provider != EmailProviders.AzureCommunication || s.AzureCommunication.ConnectionString.Contains("endpoint=", StringComparison.OrdinalIgnoreCase),
                "Email:AzureCommunication:ConnectionString is required (endpoint=https://…;accesskey=…).")
            .Validate(
                s => s.Provider != EmailProviders.AmazonSes || IsAwsRegion(s.AmazonSes.Region),
                "Email:AmazonSes:Region is required (an AWS region where the sender is verified, e.g. eu-west-1).")
            .ValidateOnStart();

        services.AddSingleton<NoOpEmailSender>();
        services.AddSingleton<SmtpEmailSender>();
        services.AddSingleton<AzureCommunicationEmailSender>();
        services.AddSingleton<AmazonSesEmailSender>();
        services.AddHttpClient<ResendEmailSender>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<SendGridEmailSender>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<BrevoEmailSender>(c => c.Timeout = TimeSpan.FromSeconds(30));

        services.AddScoped<IEmailSender>(sp => sp.GetRequiredService<IOptions<EmailSettings>>().Value.Provider switch
        {
            EmailProviders.Smtp => sp.GetRequiredService<SmtpEmailSender>(),
            EmailProviders.Resend => sp.GetRequiredService<ResendEmailSender>(),
            EmailProviders.SendGrid => sp.GetRequiredService<SendGridEmailSender>(),
            EmailProviders.Brevo => sp.GetRequiredService<BrevoEmailSender>(),
            EmailProviders.AzureCommunication => sp.GetRequiredService<AzureCommunicationEmailSender>(),
            EmailProviders.AmazonSes => sp.GetRequiredService<AmazonSesEmailSender>(),
            _ => sp.GetRequiredService<NoOpEmailSender>()
        });

        services.AddScoped<EmailOutboxProcessor>();
        if (configuration.GetValue("Email:WorkerEnabled", true))
        {
            services.AddHostedService<EmailOutboxWorker>();
        }

        return services;
    }

    private static bool IsAwsRegion(string? value)
    {
        return !string.IsNullOrWhiteSpace(value) && Amazon.RegionEndpoint.EnumerableAllRegions.Any(r => string.Equals(r.SystemName, value, StringComparison.Ordinal));
    }

    private static bool IsEmail(string? value)
    {
        return !string.IsNullOrWhiteSpace(value) && System.Net.Mail.MailAddress.TryCreate(value, out _);
    }
}

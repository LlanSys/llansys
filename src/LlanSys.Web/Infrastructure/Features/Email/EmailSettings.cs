namespace LlanSys.Web.Infrastructure.Features.Email;

/// <summary>Configuration section <c>Email</c>. <see cref="Provider"/> picks how mail leaves the app.</summary>
public sealed class EmailSettings
{
    public const string SectionName = "Email";

    /// <summary>NoOp | Smtp | Resend | SendGrid | Brevo | AzureCommunication | AmazonSes.</summary>
    public string Provider { get; set; } = EmailProviders.NoOp;

    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = "LlanSys";

    /// <summary>Where staff alerts for new leads and trial requests go (a shared inbox).</summary>
    public string StaffNotificationAddress { get; set; } = string.Empty;

    /// <summary>NoOp silently drops mail. It is refused in Production unless this is explicitly set.</summary>
    public bool AllowNoOpInProduction
    {
        get; set;
    }

    /// <summary>How often the outbox worker looks for due emails.</summary>
    public int PollSeconds { get; set; } = 10;

    public SmtpSettings Smtp { get; set; } = new();

    public ApiKeySettings Resend { get; set; } = new();

    public ApiKeySettings SendGrid { get; set; } = new();

    public ApiKeySettings Brevo { get; set; } = new();

    public AzureCommunicationSettings AzureCommunication { get; set; } = new();

    public AmazonSesSettings AmazonSes { get; set; } = new();

    /// <summary>
    /// Amazon SES (API v2). Credentials come from the host's IAM role (ECS task role, EC2 instance profile) or the
    /// standard AWS_* variables; no keys in settings. The FromAddress must be on a domain verified in SES.
    /// </summary>
    public sealed class AmazonSesSettings
    {
        /// <summary>SES region, e.g. eu-west-1. Must be where the sending identity is verified.</summary>
        public string Region { get; set; } = string.Empty;

        /// <summary>Optional SES configuration set (bounce/complaint tracking).</summary>
        public string? ConfigurationSet
        {
            get; set;
        }
    }

    /// <summary>Azure Communication Services Email. The FromAddress must be on a domain verified in ACS.</summary>
    public sealed class AzureCommunicationSettings
    {
        /// <summary>From the ACS resource's "Keys" page: endpoint=https://…;accesskey=…</summary>
        public string ConnectionString { get; set; } = string.Empty;
    }

    public sealed class SmtpSettings
    {
        public string Host { get; set; } = string.Empty;

        public int Port { get; set; } = 587;

        /// <summary>None (local catchers such as Mailpit) | StartTls | SslOnConnect.</summary>
        public string Security { get; set; } = "StartTls";

        public string? Username
        {
            get; set;
        }

        public string? Password
        {
            get; set;
        }
    }

    public sealed class ApiKeySettings
    {
        public string ApiKey { get; set; } = string.Empty;
    }
}

public static class EmailProviders
{
    public const string NoOp = "NoOp";
    public const string Smtp = "Smtp";
    public const string Resend = "Resend";
    public const string SendGrid = "SendGrid";
    public const string Brevo = "Brevo";
    public const string AzureCommunication = "AzureCommunication";
    public const string AmazonSes = "AmazonSes";

    public static readonly string[] All = [NoOp, Smtp, Resend, SendGrid, Brevo, AzureCommunication, AmazonSes];
}

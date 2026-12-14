using System.Text.Json;
using System.Text.Json.Serialization;

namespace LlanSys.Aws.Cdk;

/// <summary>
/// ops/deploy/aws/config/&lt;environment&gt;.json. Terraform reads the same file, so every field here has the same
/// meaning there (see terraform/config.tf).
/// </summary>
public sealed record DeployConfig
{
    public string Iac { get; init; } = "cdk";

    public required string Prefix
    {
        get; init;
    }

    public required string Environment
    {
        get; init;
    }

    public required string Account
    {
        get; init;
    }

    public required string Region
    {
        get; init;
    }

    public required string PublicOrigin
    {
        get; init;
    }

    public FeatureFlags Features { get; init; } = new();

    public RegistryConfig Registry { get; init; } = new();

    public NetworkConfig Network { get; init; } = new();

    public WebConfig Web { get; init; } = new();

    public DatabaseConfig Database { get; init; } = new();

    public DomainConfig Domain { get; init; } = new();

    public SesConfig Ses { get; init; } = new();

    public int LogRetentionDays { get; init; } = 30;

    public Dictionary<string, string> AppSettings { get; init; } = [];

    public string[] AppSecretKeys { get; init; } = [];

    /// <summary>e.g. llansys-production; prefixes every resource name.</summary>
    [JsonIgnore]
    public string Name => $"{Prefix}-{Environment}";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };

    public static DeployConfig Load(string path)
    {
        var config = JsonSerializer.Deserialize<DeployConfig>(File.ReadAllText(path), JsonOptions)
            ?? throw new InvalidOperationException($"{path} is empty.");
        config.Validate();
        return config;
    }

    private void Validate()
    {
        static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException($"AWS deploy config: {message}");
            }
        }

        Require(Features.Database is "rds" or "external", "features.database must be rds or external.");
        Require(Features.Media is "s3" or "app", "features.media must be s3 or app.");
        Require(Features.Email is "ses" or "app", "features.email must be ses or app.");
        Require(Registry.Type is "ecr" or "external", "registry.type must be ecr or external.");
        Require(Features.Database != "external" || Database.ExternalConnectionSecretArn.Length > 0, "database.externalConnectionSecretArn is required when features.database is external.");
        Require(!Features.Https || Domain.CertificateArn.Length > 0, "domain.certificateArn is required when features.https is true (request it once in ACM).");
        Require(Features.Email != "ses" || (Ses.Identity.Length > 0 && Ses.FromAddress.Length > 0), "ses.identity and ses.fromAddress are required when features.email is ses.");
        Require(Network.AvailabilityZones is >= 2 and <= 3, "network.availabilityZones must be 2 or 3 (the load balancer and RDS need two).");
    }
}

public sealed record FeatureFlags
{
    /// <summary>rds = create PostgreSQL on RDS; external = use the connection string in database.externalConnectionSecretArn.</summary>
    public string Database { get; init; } = "rds";

    /// <summary>s3 = create a bucket and use it through the task role; app = take Media__* from appSettings/appSecretKeys.</summary>
    public string Media { get; init; } = "s3";

    /// <summary>ses = verify the SES identity and send through the task role; app = take Email__* from appSettings/appSecretKeys.</summary>
    public string Email { get; init; } = "ses";

    /// <summary>true = HTTPS listener with domain.certificateArn and HTTP redirect; false = HTTP only (first trial run).</summary>
    public bool Https { get; init; } = true;
}

public sealed record RegistryConfig
{
    /// <summary>ecr = repositories in this account (deploy.ps1 creates them and copies images); external = e.g. ghcr.io.</summary>
    public string Type { get; init; } = "ecr";

    /// <summary>ECR repository name, or a full path such as ghcr.io/llansys/llansys-web when external.</summary>
    public string WebRepository { get; init; } = "llansys-web";

    public string MigrateRepository { get; init; } = "llansys-migrate";

    /// <summary>External private registries only: a Secrets Manager secret with {"username":"…","password":"…"}.</summary>
    public string CredentialsSecretArn { get; init; } = string.Empty;
}

public sealed record NetworkConfig
{
    public string VpcCidr { get; init; } = "10.40.0.0/16";

    public int AvailabilityZones { get; init; } = 2;
}

public sealed record WebConfig
{
    public int Cpu { get; init; } = 512;

    public int MemoryMiB { get; init; } = 1024;

    public int MinTasks { get; init; } = 1;

    public int MaxTasks { get; init; } = 2;

    public int CpuTargetPercent { get; init; } = 70;
}

public sealed record DatabaseConfig
{
    public string InstanceClass { get; init; } = "db.t4g.micro";

    public string EngineVersion { get; init; } = "17";

    public int StorageGiB { get; init; } = 20;

    public int MaxStorageGiB { get; init; } = 50;

    public int BackupRetentionDays { get; init; } = 7;

    public bool MultiAz
    {
        get; init;
    }

    public bool DeletionProtection { get; init; } = true;

    public string ExternalConnectionSecretArn { get; init; } = string.Empty;
}

public sealed record DomainConfig
{
    public string[] Names { get; init; } = [];

    public string CertificateArn { get; init; } = string.Empty;
}

public sealed record SesConfig
{
    public string Identity { get; init; } = string.Empty;

    public string FromAddress { get; init; } = string.Empty;
}

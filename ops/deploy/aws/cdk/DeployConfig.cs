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

    /// <summary>server = one EC2 instance running the ops/deploy/vps kit (default); fargate = ECS Fargate behind an ALB.</summary>
    public string Compute { get; init; } = "server";

    [JsonIgnore]
    public bool IsServer => Compute == "server";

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

    public ServerConfig Server { get; init; } = new();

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
        config = config with
        {
            Features = config.Features with
            {
                Database = config.Features.Database ?? (config.IsServer ? "local" : "rds")
            }
        };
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

        Require(Compute is "server" or "fargate", "compute must be server or fargate.");
        Require(Features.Database is "local" or "rds" or "external", "features.database must be local, rds or external.");
        Require(IsServer || Features.Database != "local", "features.database local (PostgreSQL on the instance) needs compute server.");
        Require(!IsServer || Environment is "production" or "staging", "compute server supports environment production or staging (the names ops/deploy/vps/scripts/deploy.sh accepts).");
        Require(!IsServer || Server.SshCidr.Length == 0 || Server.SshCidr.Contains('/', StringComparison.Ordinal), "server.sshCidr must be a CIDR such as 203.0.113.10/32, or empty to keep port 22 closed.");
        Require(!IsServer || Server.BackupAgeRecipient.Length == 0 || Server.BackupAgeRecipient.StartsWith("age1", StringComparison.Ordinal), "server.backupAgeRecipient must be an age public key (age1...).");
        Require(Features.Media is "s3" or "app", "features.media must be s3 or app.");
        Require(Features.Email is "ses" or "app", "features.email must be ses or app.");
        Require(Registry.Type is "ecr" or "external", "registry.type must be ecr or external.");
        Require(Features.Database != "external" || Database.ExternalConnectionSecretArn.Length > 0, "database.externalConnectionSecretArn is required when features.database is external.");
        Require(IsServer || !Features.Https || Domain.CertificateArn.Length > 0, "domain.certificateArn is required when features.https is true (request it once in ACM).");
        Require(Features.Email != "ses" || (Ses.Identity.Length > 0 && Ses.FromAddress.Length > 0), "ses.identity and ses.fromAddress are required when features.email is ses.");
        Require(Network.AvailabilityZones is >= 2 and <= 3, "network.availabilityZones must be 2 or 3 (the load balancer and RDS need two).");
    }
}

public sealed record FeatureFlags
{
    /// <summary>
    /// local = PostgreSQL in a container on the instance (server only; the default there); rds = create PostgreSQL on
    /// RDS (the default for fargate); external = use the connection string in database.externalConnectionSecretArn.
    /// </summary>
    public string? Database
    {
        get; init;
    }

    /// <summary>s3 = create a bucket and use it through the task role; app = take Media__* from appSettings/appSecretKeys.</summary>
    public string Media { get; init; } = "s3";

    /// <summary>ses = verify the SES identity and send through the task role; app = take Email__* from appSettings/appSecretKeys.</summary>
    public string Email { get; init; } = "ses";

    /// <summary>
    /// fargate: true = HTTPS listener with domain.certificateArn and HTTP redirect; false = HTTP only (first trial run).
    /// server: not used; Caddy gets free Let's Encrypt certificates for domain.names once DNS points at the Elastic IP.
    /// </summary>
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

public sealed record ServerConfig
{
    /// <summary>x86_64 burstable type (the images are built for x86_64), sized for the web app plus PostgreSQL.</summary>
    public string InstanceType { get; init; } = "t3.small";

    public int VolumeGiB { get; init; } = 30;

    /// <summary>Who may SSH in, e.g. 203.0.113.10/32. Empty = port 22 closed (use SSM Session Manager).</summary>
    public string SshCidr { get; init; } = string.Empty;

    /// <summary>Public key for the "llansys" admin user. Empty = no SSH key installed.</summary>
    public string SshPublicKey { get; init; } = string.Empty;

    /// <summary>
    /// Ubuntu 24.04 AMI. Empty = deploy.ps1 takes Canonical's current one on the first deploy and records it in SSM
    /// (/&lt;name&gt;/server-ami), because a different AMI replaces the instance and its local data.
    /// </summary>
    public string AmiId { get; init; } = string.Empty;

    /// <summary>Contact address Let's Encrypt sends expiry warnings to (optional).</summary>
    public string AcmeEmail { get; init; } = string.Empty;

    /// <summary>age public key backups are encrypted with (features.database local). Empty = no nightly backup.</summary>
    public string BackupAgeRecipient { get; init; } = string.Empty;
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

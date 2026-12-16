using Amazon.CDK;
using Amazon.CDK.AWS.ApplicationAutoScaling;
using Amazon.CDK.AWS.CertificateManager;
using Amazon.CDK.AWS.EC2;
using Amazon.CDK.AWS.ECR;
using Amazon.CDK.AWS.ECS;
using Amazon.CDK.AWS.ElasticLoadBalancingV2;
using Amazon.CDK.AWS.IAM;
using Amazon.CDK.AWS.Logs;
using Amazon.CDK.AWS.RDS;
using Amazon.CDK.AWS.S3;
using Amazon.CDK.AWS.SecretsManager;
using Amazon.CDK.AWS.SES;
using Constructs;
using HealthCheck = Amazon.CDK.AWS.ElasticLoadBalancingV2.HealthCheck;
using Protocol = Amazon.CDK.AWS.ECS.Protocol;
using Secret = Amazon.CDK.AWS.SecretsManager.Secret;

namespace LlanSys.Aws.Cdk;

public sealed class ReleaseInput
{
    public required string WebImageTag
    {
        get; init;
    }

    public required string MigrateImageTag
    {
        get; init;
    }

    /// <summary>false on the very first deploy, until the migrate task has created the schema.</summary>
    public bool WebEnabled { get; init; } = true;
}

/// <summary>
/// LlanSys on ECS Fargate behind an ALB (sticky sessions for Blazor Server), RDS PostgreSQL, S3 media and SES email.
/// The Terraform module in ../terraform builds the same resources with the same names from the same config file.
/// </summary>
public sealed class LlanSysStack : Stack
{
    private readonly string[] zones = [];

    /// <summary>Fixed zones, so synth needs no AWS lookup and matches Terraform.</summary>
    public override string[] AvailabilityZones => zones;

    public LlanSysStack(Construct scope, string id, DeployConfig config, ReleaseInput release, IStackProps props)
        : base(scope, id, props)
    {
        var name = config.Name;
        zones = [.. "abc".Take(config.Network.AvailabilityZones).Select(z => $"{config.Region}{z}")];
        Tags.SetTag("Project", config.Prefix);
        Tags.SetTag("Environment", config.Environment);

        // ---- Network: public subnets for the ALB and tasks (no NAT gateway, ~$32/month saved); isolated for RDS.
        var vpc = new Vpc(
            this,
            "Vpc",
            new VpcProps
                {
                    VpcName = name,
                    IpAddresses = IpAddresses.Cidr(config.Network.VpcCidr),
                    AvailabilityZones = zones,
                    NatGateways = 0,
                    SubnetConfiguration =
                    [
                        new SubnetConfiguration { Name = "public", SubnetType = SubnetType.PUBLIC, CidrMask = 24 },
                        new SubnetConfiguration { Name = "data", SubnetType = SubnetType.PRIVATE_ISOLATED, CidrMask = 24 }
                    ]
                });

        var albSg = new SecurityGroup(this, "AlbSg", new SecurityGroupProps { Vpc = vpc, SecurityGroupName = $"{name}-alb", Description = "Public HTTP(S) to the load balancer" });
        albSg.AddIngressRule(Peer.AnyIpv4(), Port.Tcp(80), "HTTP");
        albSg.AddIngressRule(Peer.AnyIpv4(), Port.Tcp(443), "HTTPS");
        albSg.AddIngressRule(Peer.AnyIpv6(), Port.Tcp(80), "HTTP");
        albSg.AddIngressRule(Peer.AnyIpv6(), Port.Tcp(443), "HTTPS");

        var appSg = new SecurityGroup(this, "AppSg", new SecurityGroupProps { Vpc = vpc, SecurityGroupName = $"{name}-app", Description = "Web and migrate tasks" });
        appSg.AddIngressRule(albSg, Port.Tcp(8080), "From the load balancer only");

        // ---- Secrets: app secrets (filled in by hand after the first deploy) and the database connection string.
        var appSecretTemplate = config.AppSecretKeys.ToDictionary(k => k, _ => string.Empty, StringComparer.Ordinal);
        var appSecret = new Secret(
            this,
            "AppSecret",
            new SecretProps
                {
                    SecretName = $"{name}/app",
                    Description = "LlanSys app secrets. Fill in the empty values; Platform__IpHashPepper is generated.",
                    GenerateSecretString = new SecretStringGenerator
                    {
                        SecretStringTemplate = System.Text.Json.JsonSerializer.Serialize(appSecretTemplate),
                        GenerateStringKey = "Platform__IpHashPepper",
                        ExcludePunctuation = true,
                        PasswordLength = 64
                    }
                });

        ISecret connectionSecret;
        if (config.Features.Database == "rds")
        {
            var dbSg = new SecurityGroup(this, "DbSg", new SecurityGroupProps { Vpc = vpc, SecurityGroupName = $"{name}-db", Description = "PostgreSQL from the app tasks" });
            dbSg.AddIngressRule(appSg, Port.Tcp(5432), "From web and migrate tasks");

            var dbCredentials = new DatabaseSecret(this, "DbCredentials", new DatabaseSecretProps { Username = "llansys", SecretName = $"{name}/db-admin", ExcludeCharacters = " %+~`#$&*()|[]{}:;<>?!'/@\"\\=," });
            var db = new DatabaseInstance(
                this,
                "Db",
                new DatabaseInstanceProps
                    {
                        InstanceIdentifier = name,
                        Engine = DatabaseInstanceEngine.Postgres(new PostgresInstanceEngineProps { Version = PostgresEngineVersion.Of(config.Database.EngineVersion, config.Database.EngineVersion) }),
                        InstanceType = new Amazon.CDK.AWS.EC2.InstanceType(config.Database.InstanceClass.Replace("db.", string.Empty, StringComparison.Ordinal)),
                        Vpc = vpc,
                        VpcSubnets = new SubnetSelection { SubnetType = SubnetType.PRIVATE_ISOLATED },
                        SecurityGroups = [dbSg],
                        Credentials = Credentials.FromSecret(dbCredentials),
                        DatabaseName = "llansys",
                        AllocatedStorage = config.Database.StorageGiB,
                        MaxAllocatedStorage = config.Database.MaxStorageGiB,
                        StorageType = StorageType.GP3,
                        StorageEncrypted = true,
                        MultiAz = config.Database.MultiAz,
                        BackupRetention = Duration.Days(config.Database.BackupRetentionDays),
                        DeletionProtection = config.Database.DeletionProtection,
                        RemovalPolicy = config.Database.DeletionProtection ? RemovalPolicy.SNAPSHOT : RemovalPolicy.DESTROY,
                        PubliclyAccessible = false,
                        AutoMinorVersionUpgrade = true
                    });

            // CloudFormation resolves the password reference inside the new secret, so it never appears in the template.
            connectionSecret = new Secret(
                this,
                "DbConnection",
                new SecretProps
                    {
                        SecretName = $"{name}/db-connection",
                        Description = "Npgsql connection string used as ConnectionStrings__Default",
                        SecretStringValue = SecretValue.UnsafePlainText(Fn.Join(string.Empty,
                        [
                            "Host=", db.DbInstanceEndpointAddress,
                            ";Port=", db.DbInstanceEndpointPort,
                            ";Database=llansys;Username=llansys;Password=", dbCredentials.SecretValueFromJson("password").UnsafeUnwrap(),
                            ";SSL Mode=Require;Maximum Pool Size=50"
                        ]))
                    });
            new CfnOutput(this, "DbEndpoint", new CfnOutputProps { Value = db.DbInstanceEndpointAddress });
        }
        else
        {
            connectionSecret = Secret.FromSecretCompleteArn(this, "DbConnection", config.Database.ExternalConnectionSecretArn);
        }

        // ---- Identity the app runs as: S3 and SES rights live here, so no keys in settings.
        var taskRole = new Role(this, "TaskRole", new RoleProps { RoleName = $"{name}-task", AssumedBy = new ServicePrincipal("ecs-tasks.amazonaws.com") });

        var environment = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Production",
            ["PublicSite__PublicOrigin"] = config.PublicOrigin,
            ["DataProtection__Store"] = "Database",
            ["ReverseProxy__Enabled"] = "true",
            // Tasks accept traffic from the ALB security group only, and the ALB sets X-Forwarded-For.
            ["ReverseProxy__TrustAllProxies"] = "true",
            ["Media__CleanupEnabled"] = "true"
        };

        if (config.Features.Media == "s3")
        {
            var bucket = new Bucket(
                this,
                "Media",
                new BucketProps
                    {
                        BucketName = $"{name}-media-{config.Account}",
                        BlockPublicAccess = BlockPublicAccess.BLOCK_ALL,
                        Encryption = BucketEncryption.S3_MANAGED,
                        EnforceSSL = true,
                        RemovalPolicy = RemovalPolicy.RETAIN
                    });
            bucket.GrantReadWrite(taskRole);
            bucket.GrantDelete(taskRole);
            environment["Media__Provider"] = "S3";
            environment["Media__S3__Bucket"] = bucket.BucketName;
            environment["Media__S3__Region"] = config.Region;
        }

        if (config.Features.Email == "ses")
        {
            var identity = new EmailIdentity(this, "SesIdentity", new EmailIdentityProps { Identity = Identity.Domain(config.Ses.Identity) });
            taskRole.AddToPolicy(new PolicyStatement(new PolicyStatementProps
            {
                Actions = ["ses:SendEmail", "ses:SendRawEmail"],
                Resources = [$"arn:aws:ses:{config.Region}:{config.Account}:identity/{config.Ses.Identity}"]
            }));
            environment["Email__Provider"] = "AmazonSes";
            environment["Email__AmazonSes__Region"] = config.Region;
            environment["Email__FromAddress"] = config.Ses.FromAddress;
            for (var i = 0; i < 3; i++)
            {
                var record = i switch
                {
                    0 => (identity.DkimDnsTokenName1, identity.DkimDnsTokenValue1),
                    1 => (identity.DkimDnsTokenName2, identity.DkimDnsTokenValue2),
                    _ => (identity.DkimDnsTokenName3, identity.DkimDnsTokenValue3)
                };
                new CfnOutput(this, $"SesDkimCname{i + 1}", new CfnOutputProps { Value = Fn.Join(" CNAME ", [record.Item1, record.Item2]) });
            }
        }

        foreach (var (key, value) in config.AppSettings)
        {
            environment[key] = value;
        }

        var secrets = new Dictionary<string, Amazon.CDK.AWS.ECS.Secret>(StringComparer.Ordinal)
        {
            ["ConnectionStrings__Default"] = Amazon.CDK.AWS.ECS.Secret.FromSecretsManager(connectionSecret),
            ["Platform__IpHashPepper"] = Amazon.CDK.AWS.ECS.Secret.FromSecretsManager(appSecret, "Platform__IpHashPepper")
        };
        foreach (var key in config.AppSecretKeys)
        {
            secrets[key] = Amazon.CDK.AWS.ECS.Secret.FromSecretsManager(appSecret, key);
        }

        // ---- Images.
        ContainerImage Image(string repository, string tag, string id)
        {
            if (config.Registry.Type == "ecr")
            {
                return ContainerImage.FromEcrRepository(Repository.FromRepositoryName(this, id, repository), tag);
            }

            return config.Registry.CredentialsSecretArn.Length > 0
                ? ContainerImage.FromRegistry($"{repository}:{tag}", new RepositoryImageProps { Credentials = Secret.FromSecretCompleteArn(this, id + "Credentials", config.Registry.CredentialsSecretArn) })
                : ContainerImage.FromRegistry($"{repository}:{tag}");
        }

        var logs = new LogGroup(
            this,
            "Logs",
            new LogGroupProps
                {
                    LogGroupName = $"/ecs/{name}",
                    Retention = Retention(config.LogRetentionDays),
                    RemovalPolicy = RemovalPolicy.DESTROY
                });

        var cluster = new Cluster(this, "Cluster", new ClusterProps { ClusterName = name, Vpc = vpc, ContainerInsightsV2 = ContainerInsights.DISABLED });

        // ---- Web.
        var web = new FargateTaskDefinition(
            this,
            "WebTask",
            new FargateTaskDefinitionProps
                {
                    Family = $"{name}-web",
                    Cpu = config.Web.Cpu,
                    MemoryLimitMiB = config.Web.MemoryMiB,
                    TaskRole = taskRole,
                    RuntimePlatform = new RuntimePlatform { CpuArchitecture = CpuArchitecture.X86_64, OperatingSystemFamily = OperatingSystemFamily.LINUX }
                });
        web.AddContainer(
            "web",
            new ContainerDefinitionOptions
                {
                    Image = Image(config.Registry.WebRepository, release.WebImageTag, "WebRepo"),
                    Environment = environment,
                    Secrets = secrets,
                    PortMappings = [new PortMapping { ContainerPort = 8080, Protocol = Protocol.TCP }],
                    Logging = LogDriver.AwsLogs(new AwsLogDriverProps { LogGroup = logs, StreamPrefix = "web" }),
                    StopTimeout = Duration.Seconds(30)
                });

        var service = new FargateService(
            this,
            "WebService",
            new FargateServiceProps
                {
                    ServiceName = $"{name}-web",
                    Cluster = cluster,
                    TaskDefinition = web,
                    DesiredCount = release.WebEnabled ? config.Web.MinTasks : 0,
                    AssignPublicIp = true,
                    VpcSubnets = new SubnetSelection { SubnetType = SubnetType.PUBLIC },
                    SecurityGroups = [appSg],
                    MinHealthyPercent = 100,
                    MaxHealthyPercent = 200,
                    CircuitBreaker = new DeploymentCircuitBreaker { Enable = true, Rollback = true },
                    HealthCheckGracePeriod = Duration.Seconds(90)
                });

        var alb = new ApplicationLoadBalancer(
            this,
            "Alb",
            new ApplicationLoadBalancerProps
                {
                    LoadBalancerName = name,
                    Vpc = vpc,
                    InternetFacing = true,
                    SecurityGroup = albSg,
                    VpcSubnets = new SubnetSelection { SubnetType = SubnetType.PUBLIC },
                    // Blazor Server keeps a WebSocket open; the default 60 s would drop idle circuits.
                    IdleTimeout = Duration.Seconds(600)
                });

        var targets = new ApplicationTargetGroup(
            this,
            "WebTargets",
            new ApplicationTargetGroupProps
                {
                    TargetGroupName = $"{name}-web",
                    Vpc = vpc,
                    Port = 8080,
                    Protocol = ApplicationProtocol.HTTP,
                    TargetType = TargetType.IP,
                    Targets = [service],
                    HealthCheck = new HealthCheck { Path = "/health/ready", HealthyHttpCodes = "200", Interval = Duration.Seconds(15), HealthyThresholdCount = 2, UnhealthyThresholdCount = 3 },
                    DeregistrationDelay = Duration.Seconds(30),
                    // Interactive Server pages hold a circuit on one task; keep each visitor there.
                    StickinessCookieDuration = Duration.Days(1)
                });

        if (config.Features.Https)
        {
            alb.AddListener(
                "Https",
                new BaseApplicationListenerProps
                    {
                        Port = 443,
                        Certificates = [ListenerCertificate.FromArn(config.Domain.CertificateArn)],
                        SslPolicy = SslPolicy.RECOMMENDED_TLS,
                        DefaultTargetGroups = [targets]
                    });
            alb.AddRedirect(new ApplicationLoadBalancerRedirectConfig { SourcePort = 80, TargetPort = 443 });
        }
        else
        {
            alb.AddListener("Http", new BaseApplicationListenerProps { Port = 80, DefaultTargetGroups = [targets] });
        }

        var scaling = service.AutoScaleTaskCount(new EnableScalingProps { MinCapacity = release.WebEnabled ? config.Web.MinTasks : 0, MaxCapacity = config.Web.MaxTasks });
        scaling.ScaleOnCpuUtilization("Cpu", new CpuUtilizationScalingProps { TargetUtilizationPercent = config.Web.CpuTargetPercent });

        // ---- Migrate: a one-off task deploy.ps1 runs (aws ecs run-task) before the web service moves to a new image.
        var migrate = new FargateTaskDefinition(
            this,
            "MigrateTask",
            new FargateTaskDefinitionProps
                {
                    Family = $"{name}-migrate",
                    Cpu = 256,
                    MemoryLimitMiB = 512,
                    RuntimePlatform = new RuntimePlatform { CpuArchitecture = CpuArchitecture.X86_64, OperatingSystemFamily = OperatingSystemFamily.LINUX }
                });
        migrate.AddContainer(
            "migrate",
            new ContainerDefinitionOptions
                {
                    Image = Image(config.Registry.MigrateRepository, release.MigrateImageTag, "MigrateRepo"),
                    Secrets = new Dictionary<string, Amazon.CDK.AWS.ECS.Secret>(StringComparer.Ordinal) { ["ConnectionStrings__Default"] = Amazon.CDK.AWS.ECS.Secret.FromSecretsManager(connectionSecret) },
                    Logging = LogDriver.AwsLogs(new AwsLogDriverProps { LogGroup = logs, StreamPrefix = "migrate" })
                });

        // ---- Outputs (same names as the Terraform outputs; deploy.ps1 reads them).
        Output("AlbDnsName", alb.LoadBalancerDnsName);
        Output("ClusterName", cluster.ClusterName);
        Output("WebServiceName", service.ServiceName);
        Output("MigrateTaskFamily", migrate.Family);
        Output("TaskSubnets", Fn.Join(",", vpc.PublicSubnets.Select(s => s.SubnetId).ToArray()));
        Output("TaskSecurityGroup", appSg.SecurityGroupId);
        Output("AppSecretArn", appSecret.SecretArn);
        Output("LogGroup", logs.LogGroupName);
    }

    /// <summary>The .NET enum values are not day counts, so map the ones Terraform also accepts.</summary>
    private static RetentionDays Retention(int days)
    {
        return days switch
        {
            7 => RetentionDays.ONE_WEEK,
            14 => RetentionDays.TWO_WEEKS,
            30 => RetentionDays.ONE_MONTH,
            60 => RetentionDays.TWO_MONTHS,
            90 => RetentionDays.THREE_MONTHS,
            180 => RetentionDays.SIX_MONTHS,
            365 => RetentionDays.ONE_YEAR,
            _ => throw new InvalidOperationException("logRetentionDays must be 7, 14, 30, 60, 90, 180 or 365.")
        };
    }

    private void Output(string name, string value)
    {
        new CfnOutput(this, name, new CfnOutputProps { Value = value });
    }
}

using Amazon.CDK;
using LlanSys.Aws.Cdk;

// Usage (deploy.ps1 does this for you):
//   cdk deploy -c config=../config/production.json -c webImageTag=sha-1a2b3c4 -c migrateImageTag=sha-1a2b3c4
var app = new App();
var configPath = app.Node.TryGetContext("config") as string
    ?? throw new InvalidOperationException("Pass -c config=../config/<environment>.json");
var config = DeployConfig.Load(configPath);

string Context(string key)
{
    return app.Node.TryGetContext(key) as string ?? throw new InvalidOperationException($"Pass -c {key}=<image tag>");
}

var release = new ReleaseInput
{
    WebImageTag = Context("webImageTag"),
    MigrateImageTag = Context("migrateImageTag"),
    WebEnabled = !string.Equals(app.Node.TryGetContext("webEnabled") as string, "false", StringComparison.OrdinalIgnoreCase),
    ServerAmiId = app.Node.TryGetContext("serverAmiId") as string ?? string.Empty
};

_ = new LlanSysStack(
    app,
    config.Name,
    config,
    release,
    new StackProps
    {
        StackName = config.Name,
        Env = new Amazon.CDK.Environment { Account = config.Account, Region = config.Region },
        Description = config.IsServer
                ? $"LlanSys {config.Environment} (EC2 server with Elastic IP, S3, SES)"
                : $"LlanSys {config.Environment} (ECS Fargate, ALB, RDS, S3, SES)"
    });

app.Synth();

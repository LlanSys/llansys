<#
.SYNOPSIS
    Deploys a published LlanSys image tag to AWS with CDK or Terraform (same config, same resources).

.DESCRIPTION
    1. Copies the web and migrate images to ECR (registry.type = ecr).
    2. Applies the infrastructure with the NEW migrate image and the CURRENT web image.
    3. Runs the migrate task and stops if it fails, so the site never runs on an unmigrated schema.
    4. Applies again with the new web image, waits for the service to settle and checks /health/ready.
    The first deploy starts the web service at 0 tasks and raises it after the first migration.

    The tool is config "iac" unless -Tool is given. An environment stays on the tool it was created with (recorded
    in SSM at /<prefix>-<environment>/iac-tool), because the two would otherwise create duplicate resources.

    Needs: AWS CLI v2 signed in (aws sso login / aws configure), Docker for the image copy, and Node.js (CDK) or
    Terraform >= 1.10.

.EXAMPLE
    ./ops/deploy/aws/deploy.ps1 -Environment production -ImageTag sha-1a2b3c4
    ./ops/deploy/aws/deploy.ps1 -Environment staging -ImageTag sha-1a2b3c4 -Tool terraform -PlanOnly
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Environment,
    [Parameter(Mandatory)] [string] $ImageTag,
    [ValidateSet('cdk', 'terraform')] [string] $Tool,
    # Where publish-images.yml pushes the images; copied into ECR when registry.type is ecr.
    [string] $SourceRegistry = 'ghcr.io/llansys',
    [switch] $SkipImageCopy,
    [switch] $PlanOnly
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = $PSScriptRoot
$configPath = Join-Path $root "config/$Environment.json"
if (-not (Test-Path $configPath)) { throw "Missing $configPath (copy config/production.example.json)." }
$config = Get-Content $configPath -Raw | ConvertFrom-Json
if (-not $Tool) { $Tool = if ($config.iac) { $config.iac } else { 'cdk' } }
$name = "$($config.prefix)-$($config.environment)"
$region = $config.region
$env:AWS_REGION = $region

function Write-Step([string] $text) { Write-Host "`n==> $text" -ForegroundColor Cyan }

# Runs an AWS CLI lookup that may legitimately fail (not found); returns $null instead of throwing.
function Get-AwsOptional([scriptblock] $command) {
    try { $result = & $command 2>$null } catch { $result = $null }
    $global:LASTEXITCODE = 0
    if ($result -eq 'None') { return $null }
    return $result
}

# ---- Guard: one tool per environment.
Write-Step "Checking AWS account and IaC tool ($Tool)"
$account = aws sts get-caller-identity --query Account --output text
if ($account -ne $config.account) { throw "Signed in to account $account, but $configPath is for $($config.account)." }
$toolParameter = "/$name/iac-tool"
$recordedTool = Get-AwsOptional { aws ssm get-parameter --name $toolParameter --query Parameter.Value --output text }
if ($recordedTool -and $recordedTool -ne $Tool) {
    throw "$name was created with $recordedTool. Deploy it with -Tool $recordedTool (switching tools needs a migration, see ops/deploy/README.md)."
}

# ---- Images.
if ($config.registry.type -eq 'ecr' -and -not $SkipImageCopy -and -not $PlanOnly) {
    Write-Step "Copying images $ImageTag from $SourceRegistry to ECR"
    $ecr = "$account.dkr.ecr.$region.amazonaws.com"
    aws ecr get-login-password | docker login --username AWS --password-stdin $ecr
    foreach ($repository in @($config.registry.webRepository, $config.registry.migrateRepository)) {
        if (-not (Get-AwsOptional { aws ecr describe-repositories --repository-names $repository --query 'repositories[0].repositoryName' --output text })) {
            aws ecr create-repository --repository-name $repository --image-scanning-configuration scanOnPush=true --image-tag-mutability IMMUTABLE | Out-Null
            # Keep the last 30 images; older tags cannot be redeployed after this.
            $policy = '{"rules":[{"rulePriority":1,"description":"keep 30","selection":{"tagStatus":"any","countType":"imageCountMoreThan","countNumber":30},"action":{"type":"expire"}}]}'
            aws ecr put-lifecycle-policy --repository-name $repository --lifecycle-policy-text $policy | Out-Null
        }
        if (Get-AwsOptional { aws ecr describe-images --repository-name $repository --image-ids imageTag=$ImageTag --query 'imageDetails[0].imageDigest' --output text }) { Write-Host "$repository`:$ImageTag already in ECR"; continue }
        $source = "$SourceRegistry/$repository`:$ImageTag"
        docker pull $source
        docker tag $source "$ecr/$repository`:$ImageTag"
        docker push "$ecr/$repository`:$ImageTag"
    }
}

# ---- Apply / outputs for each tool.
$outputsFile = Join-Path ([IO.Path]::GetTempPath()) "llansys-$name-outputs.json"

function Invoke-Infrastructure([string] $webTag, [string] $migrateTag, [bool] $webEnabled) {
    $enabled = $webEnabled.ToString().ToLowerInvariant()
    if ($Tool -eq 'cdk') {
        Push-Location (Join-Path $root 'cdk')
        try {
            $context = @('-c', "config=$configPath", '-c', "webImageTag=$webTag", '-c', "migrateImageTag=$migrateTag", '-c', "webEnabled=$enabled")
            if ($PlanOnly) { npx -y aws-cdk@2 diff @context; return }
            npx -y aws-cdk@2 deploy @context --require-approval never --outputs-file $outputsFile
        }
        finally { Pop-Location }
    }
    else {
        Push-Location (Join-Path $root 'terraform')
        try {
            $backend = "backend-$Environment.hcl"
            if (-not (Test-Path $backend)) { throw "Missing terraform/$backend (copy backend.hcl.example)." }
            terraform init -input=false -reconfigure "-backend-config=$backend" | Out-Null
            $vars = @("-var=config_file=$configPath", "-var=web_image_tag=$webTag", "-var=migrate_image_tag=$migrateTag", "-var=web_enabled=$enabled")
            if ($PlanOnly) { terraform plan -input=false @vars; return }
            terraform apply -input=false -auto-approve @vars
            terraform output -json | Set-Content $outputsFile
        }
        finally { Pop-Location }
    }
}

function Get-Outputs {
    $raw = Get-Content $outputsFile -Raw | ConvertFrom-Json
    if ($Tool -eq 'cdk') { return $raw.$name }
    $flat = [ordered]@{}
    foreach ($p in $raw.PSObject.Properties) { $flat[$p.Name] = $p.Value.value }
    return [pscustomobject]$flat
}

# ---- What runs now?
$currentWebTag = $null
$service = Get-AwsOptional { aws ecs describe-services --cluster $name --services "$name-web" --query "services[?status=='ACTIVE'].taskDefinition | [0]" --output text }
if ($service) {
    $image = aws ecs describe-task-definition --task-definition $service --query 'taskDefinition.containerDefinitions[0].image' --output text
    $currentWebTag = $image.Substring($image.LastIndexOf(':') + 1)
}
$firstDeploy = -not $currentWebTag
Write-Host ($firstDeploy ? 'First deploy: the web service starts after the first migration.' : "Web currently runs $currentWebTag.")

if ($PlanOnly) {
    Write-Step 'Plan only (target state after the deploy)'
    Invoke-Infrastructure $ImageTag $ImageTag $true
    return
}

# ---- 1. Infrastructure with the new migrate image, web unchanged.
Write-Step 'Applying infrastructure (new migrate image)'
Invoke-Infrastructure ($firstDeploy ? $ImageTag : $currentWebTag) $ImageTag (-not $firstDeploy)
aws ssm put-parameter --name $toolParameter --type String --value $Tool --overwrite | Out-Null
$out = Get-Outputs

# ---- 2. Migrate.
Write-Step 'Running database migrations'
$network = "awsvpcConfiguration={subnets=[$($out.TaskSubnets)],securityGroups=[$($out.TaskSecurityGroup)],assignPublicIp=ENABLED}"
$taskArn = aws ecs run-task --cluster $out.ClusterName --launch-type FARGATE --task-definition $out.MigrateTaskFamily `
    --network-configuration $network --query 'tasks[0].taskArn' --output text
aws ecs wait tasks-stopped --cluster $out.ClusterName --tasks $taskArn
$exitCode = aws ecs describe-tasks --cluster $out.ClusterName --tasks $taskArn --query 'tasks[0].containers[0].exitCode' --output text
if ($exitCode -ne '0') {
    throw "Migration failed (exit code $exitCode); the web service still runs the previous image. Logs: aws logs tail $($out.LogGroup) --log-stream-name-prefix migrate"
}

# ---- 3. Web on the new image.
Write-Step "Moving the web service to $ImageTag"
Invoke-Infrastructure $ImageTag $ImageTag $true
$out = Get-Outputs
aws ecs wait services-stable --cluster $out.ClusterName --services $out.WebServiceName

# ---- 4. Smoke test.
$scheme = $config.features.https ? 'https' : 'http'
$url = "${scheme}://$($out.AlbDnsName)/health/ready"
Write-Step "Smoke test $url"
$response = Invoke-WebRequest $url -SkipCertificateCheck -TimeoutSec 30 -MaximumRetryCount 10 -RetryIntervalSec 6
if ($response.StatusCode -ne 200) { throw "Health check returned $($response.StatusCode)." }

Write-Host "`nDeployed $ImageTag to $name with $Tool. Load balancer: $($out.AlbDnsName)" -ForegroundColor Green
if ($firstDeploy) {
    Write-Host "Next: fill the app secret $($out.AppSecretArn), point DNS at the load balancer and (for SES) add the DKIM records from the outputs." -ForegroundColor Yellow
}

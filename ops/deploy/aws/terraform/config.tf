# Reads ops/deploy/aws/config/<environment>.json, the file the CDK app reads (cdk/DeployConfig.cs documents each field).

variable "config_file" {
  description = "Path to the shared deploy config, e.g. ../config/production.json."
  type        = string
}

variable "web_image_tag" {
  description = "Image tag the web service runs, e.g. sha-1a2b3c4."
  type        = string
}

variable "migrate_image_tag" {
  description = "Image tag of the migrate task (deploy.ps1 moves it ahead of the web tag, migrates, then moves web)."
  type        = string
}

variable "server_ami_id" {
  description = "compute server: the instance's AMI, pinned by deploy.ps1 so a new Ubuntu release never replaces the box."
  type        = string
  default     = ""
}

variable "web_enabled" {
  description = "false on the very first deploy, until the migrate task has created the schema."
  type        = bool
  default     = true
}

locals {
  raw = jsondecode(file(var.config_file))

  compute = try(local.raw.compute, "server")

  # Defaults match DeployConfig.cs.
  config = {
    prefix          = local.raw.prefix
    environment     = local.raw.environment
    account         = local.raw.account
    region          = local.raw.region
    public_origin   = local.raw.publicOrigin
    features        = merge({ database = local.compute == "server" ? "local" : "rds", media = "s3", email = "ses", https = true }, try(local.raw.features, {}))
    registry        = merge({ type = "ecr", webRepository = "llansys-web", migrateRepository = "llansys-migrate", credentialsSecretArn = "" }, try(local.raw.registry, {}))
    network         = merge({ vpcCidr = "10.40.0.0/16", availabilityZones = 2 }, try(local.raw.network, {}))
    server          = merge({ instanceType = "t3.small", volumeGiB = 30, sshCidr = "", sshPublicKey = "", amiId = "", acmeEmail = "", backupAgeRecipient = "" }, try(local.raw.server, {}))
    web             = merge({ cpu = 512, memoryMiB = 1024, minTasks = 1, maxTasks = 2, cpuTargetPercent = 70 }, try(local.raw.web, {}))
    database        = merge({ instanceClass = "db.t4g.micro", engineVersion = "17", storageGiB = 20, maxStorageGiB = 50, backupRetentionDays = 7, multiAz = false, deletionProtection = true, externalConnectionSecretArn = "" }, try(local.raw.database, {}))
    domain          = merge({ names = [], certificateArn = "" }, try(local.raw.domain, {}))
    ses             = merge({ identity = "", fromAddress = "" }, try(local.raw.ses, {}))
    log_retention   = try(local.raw.logRetentionDays, 30)
    app_settings    = try(local.raw.appSettings, {})
    app_secret_keys = try(local.raw.appSecretKeys, [])
  }

  name  = "${local.config.prefix}-${local.config.environment}"
  zones = [for z in slice(["a", "b", "c"], 0, local.config.network.availabilityZones) : "${local.config.region}${z}"]

  is_server    = local.compute == "server"
  is_fargate   = !local.is_server
  use_rds      = local.config.features.database == "rds"
  use_local_db = local.config.features.database == "local"
  use_s3       = local.config.features.media == "s3"
  use_ses      = local.config.features.email == "ses"
  use_https    = local.config.features.https
}

# Same checks as DeployConfig.Validate, so both tools refuse the same mistakes.
check "config" {
  assert {
    condition     = contains(["server", "fargate"], local.compute) && contains(["local", "rds", "external"], local.config.features.database) && contains(["s3", "app"], local.config.features.media) && contains(["ses", "app"], local.config.features.email) && contains(["ecr", "external"], local.config.registry.type)
    error_message = "compute must be server|fargate, features.database local|rds|external, features.media s3|app, features.email ses|app, registry.type ecr|external."
  }
}

resource "terraform_data" "config_guard" {
  lifecycle {
    precondition {
      condition     = contains(["server", "fargate"], local.compute)
      error_message = "compute must be server or fargate."
    }
    precondition {
      condition     = contains(["local", "rds", "external"], local.config.features.database)
      error_message = "features.database must be local, rds or external."
    }
    precondition {
      condition     = local.is_server || !local.use_local_db
      error_message = "features.database local (PostgreSQL on the instance) needs compute server."
    }
    precondition {
      condition     = local.is_fargate || contains(["production", "staging"], local.config.environment)
      error_message = "compute server supports environment production or staging (the names ops/deploy/vps/scripts/deploy.sh accepts)."
    }
    precondition {
      condition     = local.is_fargate || local.config.server.sshCidr == "" || strcontains(local.config.server.sshCidr, "/")
      error_message = "server.sshCidr must be a CIDR such as 203.0.113.10/32, or empty to keep port 22 closed."
    }
    precondition {
      condition     = local.is_fargate || local.config.server.backupAgeRecipient == "" || startswith(local.config.server.backupAgeRecipient, "age1")
      error_message = "server.backupAgeRecipient must be an age public key (age1...)."
    }
    precondition {
      condition     = local.is_fargate || var.server_ami_id != ""
      error_message = "compute server: pass -var=server_ami_id=ami-... (deploy.ps1 pins it)."
    }
    precondition {
      condition     = local.config.features.database != "external" || local.config.database.externalConnectionSecretArn != ""
      error_message = "database.externalConnectionSecretArn is required when features.database is external."
    }
    precondition {
      condition     = local.is_server || !local.use_https || local.config.domain.certificateArn != ""
      error_message = "domain.certificateArn is required when features.https is true (request it once in ACM)."
    }
    precondition {
      condition     = !local.use_ses || (local.config.ses.identity != "" && local.config.ses.fromAddress != "")
      error_message = "ses.identity and ses.fromAddress are required when features.email is ses."
    }
    precondition {
      condition     = local.config.network.availabilityZones >= 2 && local.config.network.availabilityZones <= 3
      error_message = "network.availabilityZones must be 2 or 3."
    }
    precondition {
      condition     = contains([7, 14, 30, 60, 90, 180, 365], local.config.log_retention)
      error_message = "logRetentionDays must be 7, 14, 30, 60, 90, 180 or 365."
    }
  }
}

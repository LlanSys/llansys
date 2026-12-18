# compute = "server": one EC2 instance with an Elastic IP running the ops/deploy/vps kit (Docker Compose, Caddy with
# Let's Encrypt, PostgreSQL unless features.database is rds/external). deploy.ps1 copies the kit and
# server/bootstrap.sh to the ops bucket and runs the bootstrap through SSM Run Command. Same resources and names as
# LlanSysStack.BuildServer in the CDK app.

resource "aws_security_group" "server" {
  count       = local.is_server ? 1 : 0
  name        = "${local.name}-server"
  description = "Web traffic to Caddy, SSH if allowed"
  vpc_id      = aws_vpc.main.id
}

resource "aws_vpc_security_group_ingress_rule" "server" {
  for_each = local.is_server ? merge(
    {
      http4  = ["tcp", 80, "0.0.0.0/0", null, "HTTP"]
      https4 = ["tcp", 443, "0.0.0.0/0", null, "HTTPS"]
      http34 = ["udp", 443, "0.0.0.0/0", null, "HTTP/3"]
      http6  = ["tcp", 80, null, "::/0", "HTTP"]
      https6 = ["tcp", 443, null, "::/0", "HTTPS"]
      http36 = ["udp", 443, null, "::/0", "HTTP/3"]
    },
    local.config.server.sshCidr != "" ? { ssh = ["tcp", 22, local.config.server.sshCidr, null, "SSH"] } : {}
  ) : {}
  security_group_id = aws_security_group.server[0].id
  description       = each.value[4]
  ip_protocol       = each.value[0]
  from_port         = each.value[1]
  to_port           = each.value[1]
  cidr_ipv4         = each.value[2]
  cidr_ipv6         = each.value[3]
}

resource "aws_vpc_security_group_egress_rule" "server" {
  count             = local.is_server ? 1 : 0
  security_group_id = aws_security_group.server[0].id
  ip_protocol       = "-1"
  cidr_ipv4         = "0.0.0.0/0"
}

# ---- Identity of the instance: SSM agent, ECR pulls, the kit and backups, secrets, plus the app policy in app.tf.
data "aws_iam_policy_document" "ec2_assume" {
  count = local.is_server ? 1 : 0
  statement {
    actions = ["sts:AssumeRole"]
    principals {
      type        = "Service"
      identifiers = ["ec2.amazonaws.com"]
    }
  }
}

resource "aws_iam_role" "server" {
  count              = local.is_server ? 1 : 0
  name               = "${local.name}-server"
  assume_role_policy = data.aws_iam_policy_document.ec2_assume[0].json
}

resource "aws_iam_role_policy_attachment" "server" {
  for_each   = local.is_server ? toset(["AmazonSSMManagedInstanceCore", "AmazonEC2ContainerRegistryReadOnly"]) : toset([])
  role       = aws_iam_role.server[0].name
  policy_arn = "arn:aws:iam::aws:policy/${each.key}"
}

resource "aws_iam_instance_profile" "server" {
  count = local.is_server ? 1 : 0
  name  = "${local.name}-server"
  role  = aws_iam_role.server[0].name
}

# ---- Ops bucket: kit/ (read by the instance) and backups/ (encrypted nightly dumps).
resource "aws_s3_bucket" "ops" {
  count  = local.is_server ? 1 : 0
  bucket = "${local.name}-ops-${local.config.account}"

  lifecycle {
    prevent_destroy = true
  }
}

resource "aws_s3_bucket_public_access_block" "ops" {
  count                   = local.is_server ? 1 : 0
  bucket                  = aws_s3_bucket.ops[0].id
  block_public_acls       = true
  block_public_policy     = true
  ignore_public_acls      = true
  restrict_public_buckets = true
}

resource "aws_s3_bucket_server_side_encryption_configuration" "ops" {
  count  = local.is_server ? 1 : 0
  bucket = aws_s3_bucket.ops[0].id
  rule {
    apply_server_side_encryption_by_default {
      sse_algorithm = "AES256"
    }
  }
}

data "aws_iam_policy_document" "ops_tls_only" {
  count = local.is_server ? 1 : 0
  statement {
    effect    = "Deny"
    actions   = ["s3:*"]
    resources = [aws_s3_bucket.ops[0].arn, "${aws_s3_bucket.ops[0].arn}/*"]
    principals {
      type        = "*"
      identifiers = ["*"]
    }
    condition {
      test     = "Bool"
      variable = "aws:SecureTransport"
      values   = ["false"]
    }
  }
}

resource "aws_s3_bucket_policy" "ops" {
  count  = local.is_server ? 1 : 0
  bucket = aws_s3_bucket.ops[0].id
  policy = data.aws_iam_policy_document.ops_tls_only[0].json
}

# compose.yml always runs the db container; with rds/external the app uses DATABASE_CONNECTION instead.
resource "random_password" "db_local" {
  count   = local.is_server ? 1 : 0
  length  = 40
  special = false
}

resource "aws_secretsmanager_secret" "db_local" {
  count       = local.is_server ? 1 : 0
  name        = "${local.name}/db-local"
  description = "Password of the PostgreSQL container on the instance (POSTGRES_PASSWORD)"
}

resource "aws_secretsmanager_secret_version" "db_local" {
  count         = local.is_server ? 1 : 0
  secret_id     = aws_secretsmanager_secret.db_local[0].id
  secret_string = jsonencode({ password = random_password.db_local[0].result })
}

locals {
  # Secrets the bootstrap reads into the environment file: KEY -> "arn" or "arn#jsonKey".
  server_secrets = local.is_server ? merge(
    { Platform__IpHashPepper = "${aws_secretsmanager_secret.app.arn}#Platform__IpHashPepper" },
    { for k in local.config.app_secret_keys : k => "${aws_secretsmanager_secret.app.arn}#${k}" },
    { POSTGRES_PASSWORD = "${aws_secretsmanager_secret.db_local[0].arn}#password" },
    local.connection_secret_arn != "" ? { DATABASE_CONNECTION = local.connection_secret_arn } : {}
  ) : {}

  server_repository = { for k, v in { web = local.config.registry.webRepository, migrate = local.config.registry.migrateRepository } : k => local.config.registry.type == "ecr" ? "${local.registry_host}/${v}" : v }
}

data "aws_iam_policy_document" "server" {
  count = local.is_server ? 1 : 0
  statement {
    actions   = ["s3:GetObject", "s3:ListBucket"]
    resources = [aws_s3_bucket.ops[0].arn, "${aws_s3_bucket.ops[0].arn}/kit/*"]
  }
  statement {
    actions   = ["s3:GetObject", "s3:PutObject", "s3:DeleteObject"]
    resources = ["${aws_s3_bucket.ops[0].arn}/backups/*"]
  }
  statement {
    actions   = ["secretsmanager:GetSecretValue", "secretsmanager:DescribeSecret"]
    resources = compact([aws_secretsmanager_secret.app.arn, aws_secretsmanager_secret.db_local[0].arn, local.connection_secret_arn, local.config.registry.credentialsSecretArn])
  }
  statement {
    actions   = ["ssm:GetParameter", "ssm:GetParameters"]
    resources = ["arn:aws:ssm:${local.config.region}:${local.config.account}:parameter/${local.name}/server-settings"]
  }
}

resource "aws_iam_role_policy" "server" {
  count  = local.is_server ? 1 : 0
  name   = "server"
  role   = aws_iam_role.server[0].id
  policy = data.aws_iam_policy_document.server[0].json
}

resource "aws_ssm_parameter" "server_settings" {
  count       = local.is_server ? 1 : 0
  name        = "/${local.name}/server-settings"
  description = "Read by server/bootstrap.sh on the instance. Secret values stay in Secrets Manager."
  type        = "String"
  tier        = "Intelligent-Tiering"
  value = jsonencode({
    environment                  = local.config.environment
    region                       = local.config.region
    opsBucket                    = aws_s3_bucket.ops[0].bucket
    domains                      = local.config.domain.names
    acmeEmail                    = local.config.server.acmeEmail
    sshPublicKey                 = local.config.server.sshPublicKey
    backupAgeRecipient           = local.use_local_db ? local.config.server.backupAgeRecipient : ""
    webImage                     = local.server_repository.web
    migrateImage                 = local.server_repository.migrate
    registryCredentialsSecretArn = local.config.registry.credentialsSecretArn
    env                          = local.environment
    secrets                      = local.server_secrets
  })
}

# IMDSv2 only, with one more network hop so the containers (S3, SES from the app) reach the instance role.
resource "aws_instance" "server" {
  count                   = local.is_server ? 1 : 0
  ami                     = var.server_ami_id
  instance_type           = local.config.server.instanceType
  subnet_id               = aws_subnet.public[0].id
  vpc_security_group_ids  = [aws_security_group.server[0].id]
  iam_instance_profile    = aws_iam_instance_profile.server[0].name
  disable_api_termination = true

  metadata_options {
    http_endpoint               = "enabled"
    http_tokens                 = "required"
    http_put_response_hop_limit = 2
  }

  root_block_device {
    volume_type           = "gp3"
    volume_size           = local.config.server.volumeGiB
    encrypted             = true
    delete_on_termination = true
  }

  tags = { Name = local.name }

  # A replaced instance would lose PostgreSQL and media on its disk; refuse plans that would do that.
  lifecycle {
    prevent_destroy = true
  }
}

resource "aws_eip" "server" {
  count  = local.is_server ? 1 : 0
  domain = "vpc"
  tags   = { Name = local.name }
}

resource "aws_eip_association" "server" {
  count         = local.is_server ? 1 : 0
  allocation_id = aws_eip.server[0].allocation_id
  instance_id   = aws_instance.server[0].id
}

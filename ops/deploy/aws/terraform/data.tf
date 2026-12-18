# Secrets and the database.

resource "random_password" "ip_hash_pepper" {
  length  = 64
  special = false
}

# App secrets. Values are filled in by hand after the first apply; ignore_changes keeps them.
resource "aws_secretsmanager_secret" "app" {
  name        = "${local.name}/app"
  description = "LlanSys app secrets. Fill in the empty values; Platform__IpHashPepper is generated."
}

resource "aws_secretsmanager_secret_version" "app" {
  secret_id     = aws_secretsmanager_secret.app.id
  secret_string = jsonencode(merge({ for k in local.config.app_secret_keys : k => "" }, { Platform__IpHashPepper = random_password.ip_hash_pepper.result }))

  lifecycle {
    ignore_changes = [secret_string]
  }
}

# ---- RDS (features.database = "rds")

resource "aws_security_group" "db" {
  count       = local.use_rds ? 1 : 0
  name        = "${local.name}-db"
  description = "PostgreSQL from the app tasks"
  vpc_id      = aws_vpc.main.id
}

resource "aws_vpc_security_group_ingress_rule" "db_from_app" {
  count                        = local.use_rds ? 1 : 0
  security_group_id            = aws_security_group.db[0].id
  description                  = local.is_server ? "From the instance" : "From web and migrate tasks"
  ip_protocol                  = "tcp"
  from_port                    = 5432
  to_port                      = 5432
  referenced_security_group_id = local.app_security_group_id
}

resource "random_password" "db" {
  count   = local.use_rds ? 1 : 0
  length  = 32
  special = false
}

resource "aws_secretsmanager_secret" "db_admin" {
  count = local.use_rds ? 1 : 0
  name  = "${local.name}/db-admin"
}

resource "aws_secretsmanager_secret_version" "db_admin" {
  count         = local.use_rds ? 1 : 0
  secret_id     = aws_secretsmanager_secret.db_admin[0].id
  secret_string = jsonencode({ username = "llansys", password = random_password.db[0].result, host = aws_db_instance.main[0].address, port = aws_db_instance.main[0].port, dbname = "llansys", engine = "postgres" })
}

resource "aws_db_subnet_group" "main" {
  count      = local.use_rds ? 1 : 0
  name       = local.name
  subnet_ids = aws_subnet.data[*].id
}

resource "aws_db_instance" "main" {
  count                      = local.use_rds ? 1 : 0
  identifier                 = local.name
  engine                     = "postgres"
  engine_version             = local.config.database.engineVersion
  instance_class             = local.config.database.instanceClass
  db_name                    = "llansys"
  username                   = "llansys"
  password                   = random_password.db[0].result
  allocated_storage          = local.config.database.storageGiB
  max_allocated_storage      = local.config.database.maxStorageGiB
  storage_type               = "gp3"
  storage_encrypted          = true
  multi_az                   = local.config.database.multiAz
  db_subnet_group_name       = aws_db_subnet_group.main[0].name
  vpc_security_group_ids     = [aws_security_group.db[0].id]
  publicly_accessible        = false
  backup_retention_period    = local.config.database.backupRetentionDays
  deletion_protection        = local.config.database.deletionProtection
  skip_final_snapshot        = !local.config.database.deletionProtection
  final_snapshot_identifier  = local.config.database.deletionProtection ? "${local.name}-final" : null
  auto_minor_version_upgrade = true
  copy_tags_to_snapshot      = true
}

resource "aws_secretsmanager_secret" "db_connection" {
  count       = local.use_rds ? 1 : 0
  name        = "${local.name}/db-connection"
  description = "Npgsql connection string used as ConnectionStrings__Default"
}

resource "aws_secretsmanager_secret_version" "db_connection" {
  count         = local.use_rds ? 1 : 0
  secret_id     = aws_secretsmanager_secret.db_connection[0].id
  secret_string = "Host=${aws_db_instance.main[0].address};Port=${aws_db_instance.main[0].port};Database=llansys;Username=llansys;Password=${random_password.db[0].result};SSL Mode=Require;Maximum Pool Size=50"
}

locals {
  # Empty for features.database local (compose.yml's own connection string to the db container).
  connection_secret_arn = local.use_rds ? aws_secretsmanager_secret.db_connection[0].arn : local.use_local_db ? "" : local.config.database.externalConnectionSecretArn
}

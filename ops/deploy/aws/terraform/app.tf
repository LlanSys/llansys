# Media, email, identities and, for compute fargate, ECS (web service + migrate task) and the load balancer.
# compute server is in server.tf.

data "aws_iam_policy_document" "ecs_tasks_assume" {
  count = local.is_fargate ? 1 : 0
  statement {
    actions = ["sts:AssumeRole"]
    principals {
      type        = "Service"
      identifiers = ["ecs-tasks.amazonaws.com"]
    }
  }
}

# ---- Task role: what the app itself may call (S3, SES). No keys in settings.
resource "aws_iam_role" "task" {
  count              = local.is_fargate ? 1 : 0
  name               = "${local.name}-task"
  assume_role_policy = data.aws_iam_policy_document.ecs_tasks_assume[0].json
}

# ---- Execution role: what ECS needs to start the containers (images, logs, secrets).
resource "aws_iam_role" "execution" {
  count              = local.is_fargate ? 1 : 0
  name               = "${local.name}-execution"
  assume_role_policy = data.aws_iam_policy_document.ecs_tasks_assume[0].json
}

resource "aws_iam_role_policy_attachment" "execution" {
  count      = local.is_fargate ? 1 : 0
  role       = aws_iam_role.execution[0].name
  policy_arn = "arn:aws:iam::aws:policy/service-role/AmazonECSTaskExecutionRolePolicy"
}

data "aws_iam_policy_document" "execution_secrets" {
  count = local.is_fargate ? 1 : 0
  statement {
    actions   = ["secretsmanager:GetSecretValue"]
    resources = compact([aws_secretsmanager_secret.app.arn, local.connection_secret_arn, local.config.registry.credentialsSecretArn])
  }
}

resource "aws_iam_role_policy" "execution_secrets" {
  count  = local.is_fargate ? 1 : 0
  name   = "secrets"
  role   = aws_iam_role.execution[0].id
  policy = data.aws_iam_policy_document.execution_secrets[0].json
}

# ---- S3 media (features.media = "s3")
resource "aws_s3_bucket" "media" {
  count  = local.use_s3 ? 1 : 0
  bucket = "${local.name}-media-${local.config.account}"

  lifecycle {
    prevent_destroy = true
  }
}

resource "aws_s3_bucket_public_access_block" "media" {
  count                   = local.use_s3 ? 1 : 0
  bucket                  = aws_s3_bucket.media[0].id
  block_public_acls       = true
  block_public_policy     = true
  ignore_public_acls      = true
  restrict_public_buckets = true
}

resource "aws_s3_bucket_server_side_encryption_configuration" "media" {
  count  = local.use_s3 ? 1 : 0
  bucket = aws_s3_bucket.media[0].id
  rule {
    apply_server_side_encryption_by_default {
      sse_algorithm = "AES256"
    }
  }
}

data "aws_iam_policy_document" "media_tls_only" {
  count = local.use_s3 ? 1 : 0
  statement {
    effect    = "Deny"
    actions   = ["s3:*"]
    resources = [aws_s3_bucket.media[0].arn, "${aws_s3_bucket.media[0].arn}/*"]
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

resource "aws_s3_bucket_policy" "media" {
  count  = local.use_s3 ? 1 : 0
  bucket = aws_s3_bucket.media[0].id
  policy = data.aws_iam_policy_document.media_tls_only[0].json
}

# ---- SES (features.email = "ses")
resource "aws_sesv2_email_identity" "main" {
  count          = local.use_ses ? 1 : 0
  email_identity = local.config.ses.identity
}

data "aws_iam_policy_document" "task" {
  dynamic "statement" {
    for_each = local.use_s3 ? [1] : []
    content {
      actions   = ["s3:GetObject", "s3:PutObject", "s3:DeleteObject"]
      resources = ["${aws_s3_bucket.media[0].arn}/*"]
    }
  }
  dynamic "statement" {
    for_each = local.use_s3 ? [1] : []
    content {
      actions   = ["s3:ListBucket"]
      resources = [aws_s3_bucket.media[0].arn]
    }
  }
  dynamic "statement" {
    for_each = local.use_ses ? [1] : []
    content {
      actions   = ["ses:SendEmail", "ses:SendRawEmail"]
      resources = ["arn:aws:ses:${local.config.region}:${local.config.account}:identity/${local.config.ses.identity}"]
    }
  }
  # Keeps the document valid when neither S3 nor SES is on.
  statement {
    sid       = "None"
    effect    = "Deny"
    actions   = ["none:null"]
    resources = ["*"]
  }
}

# Fargate: the task role. Server: the instance role (containers reach it through IMDSv2, hop limit 2).
resource "aws_iam_role_policy" "task" {
  name   = "app"
  role   = local.is_server ? aws_iam_role.server[0].id : aws_iam_role.task[0].id
  policy = data.aws_iam_policy_document.task.json
}

# ---- What the app is told it is using. Same keys and precedence as the CDK stack.
locals {
  environment = merge(
    {
      ASPNETCORE_ENVIRONMENT   = "Production"
      PublicSite__PublicOrigin = local.config.public_origin
      DataProtection__Store    = "Database"
      Media__CleanupEnabled    = "true"
    },
    # Tasks accept traffic from the ALB security group only, and the ALB sets X-Forwarded-For.
    # (Server: compose.yml sets ReverseProxy__* for Caddy on the Docker network.)
    local.is_fargate ? {
      ReverseProxy__Enabled         = "true"
      ReverseProxy__TrustAllProxies = "true"
    } : {},
    local.use_s3 ? {
      Media__Provider   = "S3"
      Media__S3__Bucket = aws_s3_bucket.media[0].bucket
      Media__S3__Region = local.config.region
    } : {},
    # compose.yml mounts the "media" volume at /media; backup.sh includes it.
    local.is_server && !local.use_s3 && !contains(keys(local.config.app_settings), "Media__Provider") ? {
      Media__Provider  = "Local"
      Media__LocalPath = "/media"
    } : {},
    local.use_ses ? {
      Email__Provider          = "AmazonSes"
      Email__AmazonSes__Region = local.config.region
      Email__FromAddress       = local.config.ses.fromAddress
    } : {},
    local.config.app_settings
  )

  secrets = merge(
    {
      ConnectionStrings__Default = local.connection_secret_arn
      Platform__IpHashPepper     = "${aws_secretsmanager_secret.app.arn}:Platform__IpHashPepper::"
    },
    { for k in local.config.app_secret_keys : k => "${aws_secretsmanager_secret.app.arn}:${k}::" }
  )

  registry_host          = "${local.config.account}.dkr.ecr.${local.config.region}.amazonaws.com"
  web_image              = local.config.registry.type == "ecr" ? "${local.registry_host}/${local.config.registry.webRepository}:${var.web_image_tag}" : "${local.config.registry.webRepository}:${var.web_image_tag}"
  migrate_image          = local.config.registry.type == "ecr" ? "${local.registry_host}/${local.config.registry.migrateRepository}:${var.migrate_image_tag}" : "${local.config.registry.migrateRepository}:${var.migrate_image_tag}"
  repository_credentials = local.config.registry.type == "external" && local.config.registry.credentialsSecretArn != "" ? { credentialsParameter = local.config.registry.credentialsSecretArn } : null
}

resource "aws_cloudwatch_log_group" "main" {
  count             = local.is_fargate ? 1 : 0
  name              = "/ecs/${local.name}"
  retention_in_days = local.config.log_retention
}

resource "aws_ecs_cluster" "main" {
  count = local.is_fargate ? 1 : 0
  name  = local.name
  setting {
    name  = "containerInsights"
    value = "disabled"
  }
}

resource "aws_ecs_task_definition" "web" {
  count                    = local.is_fargate ? 1 : 0
  family                   = "${local.name}-web"
  requires_compatibilities = ["FARGATE"]
  network_mode             = "awsvpc"
  cpu                      = local.config.web.cpu
  memory                   = local.config.web.memoryMiB
  task_role_arn            = aws_iam_role.task[0].arn
  execution_role_arn       = aws_iam_role.execution[0].arn
  runtime_platform {
    cpu_architecture        = "X86_64"
    operating_system_family = "LINUX"
  }
  container_definitions = jsonencode([{
    name                  = "web"
    image                 = local.web_image
    essential             = true
    repositoryCredentials = local.repository_credentials
    portMappings          = [{ containerPort = 8080, protocol = "tcp" }]
    environment           = [for k in sort(keys(local.environment)) : { name = k, value = local.environment[k] }]
    secrets               = [for k in sort(keys(local.secrets)) : { name = k, valueFrom = local.secrets[k] }]
    stopTimeout           = 30
    logConfiguration = {
      logDriver = "awslogs"
      options   = { "awslogs-group" = aws_cloudwatch_log_group.main[0].name, "awslogs-region" = local.config.region, "awslogs-stream-prefix" = "web" }
    }
  }])
}

# One-off task deploy.ps1 runs (aws ecs run-task) before the web service moves to a new image.
resource "aws_ecs_task_definition" "migrate" {
  count                    = local.is_fargate ? 1 : 0
  family                   = "${local.name}-migrate"
  requires_compatibilities = ["FARGATE"]
  network_mode             = "awsvpc"
  cpu                      = 256
  memory                   = 512
  execution_role_arn       = aws_iam_role.execution[0].arn
  runtime_platform {
    cpu_architecture        = "X86_64"
    operating_system_family = "LINUX"
  }
  container_definitions = jsonencode([{
    name                  = "migrate"
    image                 = local.migrate_image
    essential             = true
    repositoryCredentials = local.repository_credentials
    secrets               = [{ name = "ConnectionStrings__Default", valueFrom = local.connection_secret_arn }]
    logConfiguration = {
      logDriver = "awslogs"
      options   = { "awslogs-group" = aws_cloudwatch_log_group.main[0].name, "awslogs-region" = local.config.region, "awslogs-stream-prefix" = "migrate" }
    }
  }])
}

# ---- Load balancer. Blazor Server keeps a WebSocket open: long idle timeout and sticky sessions.
resource "aws_lb" "main" {
  count              = local.is_fargate ? 1 : 0
  name               = local.name
  load_balancer_type = "application"
  internal           = false
  security_groups    = [aws_security_group.alb[0].id]
  subnets            = aws_subnet.public[*].id
  idle_timeout       = 600
}

resource "aws_lb_target_group" "web" {
  count                = local.is_fargate ? 1 : 0
  name                 = "${local.name}-web"
  vpc_id               = aws_vpc.main.id
  port                 = 8080
  protocol             = "HTTP"
  target_type          = "ip"
  deregistration_delay = 30

  health_check {
    path                = "/health/ready"
    matcher             = "200"
    interval            = 15
    healthy_threshold   = 2
    unhealthy_threshold = 3
  }

  stickiness {
    type            = "lb_cookie"
    cookie_duration = 86400
    enabled         = true
  }
}

resource "aws_lb_listener" "https" {
  count             = local.is_fargate && local.use_https ? 1 : 0
  load_balancer_arn = aws_lb.main[0].arn
  port              = 443
  protocol          = "HTTPS"
  ssl_policy        = "ELBSecurityPolicy-TLS13-1-2-2021-06"
  certificate_arn   = local.config.domain.certificateArn
  default_action {
    type             = "forward"
    target_group_arn = aws_lb_target_group.web[0].arn
  }
}

resource "aws_lb_listener" "http" {
  count             = local.is_fargate ? 1 : 0
  load_balancer_arn = aws_lb.main[0].arn
  port              = 80
  protocol          = "HTTP"

  dynamic "default_action" {
    for_each = local.use_https ? [1] : []
    content {
      type = "redirect"
      redirect {
        port        = "443"
        protocol    = "HTTPS"
        status_code = "HTTP_301"
      }
    }
  }

  dynamic "default_action" {
    for_each = local.use_https ? [] : [1]
    content {
      type             = "forward"
      target_group_arn = aws_lb_target_group.web[0].arn
    }
  }
}

resource "aws_ecs_service" "web" {
  count                              = local.is_fargate ? 1 : 0
  name                               = "${local.name}-web"
  cluster                            = aws_ecs_cluster.main[0].id
  task_definition                    = aws_ecs_task_definition.web[0].arn
  desired_count                      = var.web_enabled ? local.config.web.minTasks : 0
  launch_type                        = "FARGATE"
  deployment_minimum_healthy_percent = 100
  deployment_maximum_percent         = 200
  health_check_grace_period_seconds  = 90

  deployment_circuit_breaker {
    enable   = true
    rollback = true
  }

  network_configuration {
    subnets          = aws_subnet.public[*].id
    security_groups  = [aws_security_group.app[0].id]
    assign_public_ip = true
  }

  load_balancer {
    target_group_arn = aws_lb_target_group.web[0].arn
    container_name   = "web"
    container_port   = 8080
  }

  depends_on = [aws_lb_listener.http, aws_lb_listener.https]
}

resource "aws_appautoscaling_target" "web" {
  count              = local.is_fargate ? 1 : 0
  service_namespace  = "ecs"
  resource_id        = "service/${aws_ecs_cluster.main[0].name}/${aws_ecs_service.web[0].name}"
  scalable_dimension = "ecs:service:DesiredCount"
  min_capacity       = var.web_enabled ? local.config.web.minTasks : 0
  max_capacity       = local.config.web.maxTasks
}

resource "aws_appautoscaling_policy" "web_cpu" {
  count              = local.is_fargate ? 1 : 0
  name               = "${local.name}-cpu"
  service_namespace  = aws_appautoscaling_target.web[0].service_namespace
  resource_id        = aws_appautoscaling_target.web[0].resource_id
  scalable_dimension = aws_appautoscaling_target.web[0].scalable_dimension
  policy_type        = "TargetTrackingScaling"

  target_tracking_scaling_policy_configuration {
    target_value = local.config.web.cpuTargetPercent
    predefined_metric_specification {
      predefined_metric_type = "ECSServiceAverageCPUUtilization"
    }
  }
}

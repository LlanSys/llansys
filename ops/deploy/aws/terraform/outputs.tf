# Same names as the CDK stack outputs; deploy.ps1 reads either. Outputs of the other compute mode are null.

output "AlbDnsName" {
  value = local.is_fargate ? aws_lb.main[0].dns_name : null
}

output "ClusterName" {
  value = local.is_fargate ? aws_ecs_cluster.main[0].name : null
}

output "WebServiceName" {
  value = local.is_fargate ? aws_ecs_service.web[0].name : null
}

output "MigrateTaskFamily" {
  value = local.is_fargate ? aws_ecs_task_definition.migrate[0].family : null
}

output "TaskSubnets" {
  value = local.is_fargate ? join(",", aws_subnet.public[*].id) : null
}

output "TaskSecurityGroup" {
  value = local.is_fargate ? aws_security_group.app[0].id : null
}

output "AppSecretArn" {
  value = aws_secretsmanager_secret.app.arn
}

output "LogGroup" {
  value = local.is_fargate ? aws_cloudwatch_log_group.main[0].name : null
}

output "DbEndpoint" {
  value = local.use_rds ? aws_db_instance.main[0].address : null
}

output "SesDkimCnames" {
  description = "Add these CNAME records at your DNS host to verify the SES domain."
  value       = local.use_ses ? [for t in aws_sesv2_email_identity.main[0].dkim_signing_attributes[0].tokens : "${t}._domainkey.${local.config.ses.identity} CNAME ${t}.dkim.amazonses.com"] : []
}

output "ServerPublicIp" {
  description = "Point the domain's A records here (compute server)."
  value       = local.is_server ? aws_eip.server[0].public_ip : null
}

output "ServerInstanceId" {
  value = local.is_server ? aws_instance.server[0].id : null
}

output "OpsBucket" {
  value = local.is_server ? aws_s3_bucket.ops[0].bucket : null
}

output "ServerSettingsParameter" {
  value = local.is_server ? aws_ssm_parameter.server_settings[0].name : null
}

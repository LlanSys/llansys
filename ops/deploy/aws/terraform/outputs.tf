# Same names as the CDK stack outputs; deploy.ps1 reads either.

output "AlbDnsName" {
  value = aws_lb.main.dns_name
}

output "ClusterName" {
  value = aws_ecs_cluster.main.name
}

output "WebServiceName" {
  value = aws_ecs_service.web.name
}

output "MigrateTaskFamily" {
  value = aws_ecs_task_definition.migrate.family
}

output "TaskSubnets" {
  value = join(",", aws_subnet.public[*].id)
}

output "TaskSecurityGroup" {
  value = aws_security_group.app.id
}

output "AppSecretArn" {
  value = aws_secretsmanager_secret.app.arn
}

output "LogGroup" {
  value = aws_cloudwatch_log_group.main.name
}

output "DbEndpoint" {
  value = local.use_rds ? aws_db_instance.main[0].address : null
}

output "SesDkimCnames" {
  description = "Add these CNAME records at your DNS host to verify the SES domain."
  value       = local.use_ses ? [for t in aws_sesv2_email_identity.main[0].dkim_signing_attributes[0].tokens : "${t}._domainkey.${local.config.ses.identity} CNAME ${t}.dkim.amazonses.com"] : []
}

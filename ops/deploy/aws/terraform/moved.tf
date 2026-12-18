# Fargate resources gained count when compute = "server" was added; these keep existing state in place.

moved {
  from = aws_security_group.alb
  to   = aws_security_group.alb[0]
}

moved {
  from = aws_vpc_security_group_egress_rule.alb
  to   = aws_vpc_security_group_egress_rule.alb[0]
}

moved {
  from = aws_security_group.app
  to   = aws_security_group.app[0]
}

moved {
  from = aws_vpc_security_group_ingress_rule.app_from_alb
  to   = aws_vpc_security_group_ingress_rule.app_from_alb[0]
}

moved {
  from = aws_vpc_security_group_egress_rule.app
  to   = aws_vpc_security_group_egress_rule.app[0]
}

moved {
  from = aws_iam_role.task
  to   = aws_iam_role.task[0]
}

moved {
  from = aws_iam_role.execution
  to   = aws_iam_role.execution[0]
}

moved {
  from = aws_iam_role_policy_attachment.execution
  to   = aws_iam_role_policy_attachment.execution[0]
}

moved {
  from = aws_iam_role_policy.execution_secrets
  to   = aws_iam_role_policy.execution_secrets[0]
}

moved {
  from = aws_cloudwatch_log_group.main
  to   = aws_cloudwatch_log_group.main[0]
}

moved {
  from = aws_ecs_cluster.main
  to   = aws_ecs_cluster.main[0]
}

moved {
  from = aws_ecs_task_definition.web
  to   = aws_ecs_task_definition.web[0]
}

moved {
  from = aws_ecs_task_definition.migrate
  to   = aws_ecs_task_definition.migrate[0]
}

moved {
  from = aws_lb.main
  to   = aws_lb.main[0]
}

moved {
  from = aws_lb_target_group.web
  to   = aws_lb_target_group.web[0]
}

moved {
  from = aws_lb_listener.http
  to   = aws_lb_listener.http[0]
}

moved {
  from = aws_ecs_service.web
  to   = aws_ecs_service.web[0]
}

moved {
  from = aws_appautoscaling_target.web
  to   = aws_appautoscaling_target.web[0]
}

moved {
  from = aws_appautoscaling_policy.web_cpu
  to   = aws_appautoscaling_policy.web_cpu[0]
}

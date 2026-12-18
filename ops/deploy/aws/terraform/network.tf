# Public subnets for the ALB and tasks or the instance (no NAT gateway), isolated subnets for RDS. Same layout as
# the CDK Vpc.

resource "aws_vpc" "main" {
  cidr_block           = local.config.network.vpcCidr
  enable_dns_support   = true
  enable_dns_hostnames = true
  tags                 = { Name = local.name }
}

resource "aws_internet_gateway" "main" {
  vpc_id = aws_vpc.main.id
  tags   = { Name = local.name }
}

resource "aws_subnet" "public" {
  count                   = length(local.zones)
  vpc_id                  = aws_vpc.main.id
  availability_zone       = local.zones[count.index]
  cidr_block              = cidrsubnet(local.config.network.vpcCidr, 8, count.index)
  map_public_ip_on_launch = true
  tags                    = { Name = "${local.name}-public-${local.zones[count.index]}" }
}

resource "aws_subnet" "data" {
  count             = length(local.zones)
  vpc_id            = aws_vpc.main.id
  availability_zone = local.zones[count.index]
  cidr_block        = cidrsubnet(local.config.network.vpcCidr, 8, count.index + length(local.zones))
  tags              = { Name = "${local.name}-data-${local.zones[count.index]}" }
}

resource "aws_route_table" "public" {
  vpc_id = aws_vpc.main.id
  route {
    cidr_block = "0.0.0.0/0"
    gateway_id = aws_internet_gateway.main.id
  }
  tags = { Name = "${local.name}-public" }
}

resource "aws_route_table_association" "public" {
  count          = length(aws_subnet.public)
  subnet_id      = aws_subnet.public[count.index].id
  route_table_id = aws_route_table.public.id
}

# ---- Security groups

resource "aws_security_group" "alb" {
  count       = local.is_fargate ? 1 : 0
  name        = "${local.name}-alb"
  description = "Public HTTP(S) to the load balancer"
  vpc_id      = aws_vpc.main.id
}

resource "aws_vpc_security_group_ingress_rule" "alb" {
  for_each          = local.is_fargate ? { http4 = [80, "0.0.0.0/0", null], https4 = [443, "0.0.0.0/0", null], http6 = [80, null, "::/0"], https6 = [443, null, "::/0"] } : {}
  security_group_id = aws_security_group.alb[0].id
  ip_protocol       = "tcp"
  from_port         = each.value[0]
  to_port           = each.value[0]
  cidr_ipv4         = each.value[1]
  cidr_ipv6         = each.value[2]
}

resource "aws_vpc_security_group_egress_rule" "alb" {
  count                        = local.is_fargate ? 1 : 0
  security_group_id            = aws_security_group.alb[0].id
  ip_protocol                  = "tcp"
  from_port                    = 8080
  to_port                      = 8080
  referenced_security_group_id = aws_security_group.app[0].id
}

resource "aws_security_group" "app" {
  count       = local.is_fargate ? 1 : 0
  name        = "${local.name}-app"
  description = "Web and migrate tasks"
  vpc_id      = aws_vpc.main.id
}

resource "aws_vpc_security_group_ingress_rule" "app_from_alb" {
  count                        = local.is_fargate ? 1 : 0
  security_group_id            = aws_security_group.app[0].id
  description                  = "From the load balancer only"
  ip_protocol                  = "tcp"
  from_port                    = 8080
  to_port                      = 8080
  referenced_security_group_id = aws_security_group.alb[0].id
}

# Tasks pull images, read secrets and call S3/SES over the internet gateway.
resource "aws_vpc_security_group_egress_rule" "app" {
  count             = local.is_fargate ? 1 : 0
  security_group_id = aws_security_group.app[0].id
  ip_protocol       = "-1"
  cidr_ipv4         = "0.0.0.0/0"
}

# The security group the app runs in (Fargate tasks or the instance); RDS accepts connections from it.
locals {
  app_security_group_id = local.is_server ? aws_security_group.server[0].id : aws_security_group.app[0].id
}

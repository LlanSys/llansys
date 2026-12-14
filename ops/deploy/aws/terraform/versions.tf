# LlanSys on AWS with Terraform. Builds the same resources, with the same names, as the CDK app in ../cdk, from the
# same config file. Use ONE of the two per environment (deploy.ps1 enforces this).
terraform {
  required_version = ">= 1.10"

  required_providers {
    random = {
      source  = "hashicorp/random"
      version = "~> 3.6"
    }
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.0"
    }
  }

  # State in S3 with native locking. deploy.ps1 passes -backend-config=backend-<environment>.hcl
  # (copy backend.hcl.example). Without it, `terraform init -backend=false` is enough for validate.
  backend "s3" {}
}

provider "aws" {
  region              = local.config.region
  allowed_account_ids = [local.config.account]

  default_tags {
    tags = {
      Project     = local.config.prefix
      Environment = local.config.environment
      ManagedBy   = "terraform"
    }
  }
}

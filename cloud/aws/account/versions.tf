terraform {
  required_version = ">= 1.15"

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.75"
    }
  }

  # The bucket has the number of the account in its name, so cloud/aws/cloud.sh fills in the rest.
  backend "s3" {
    key          = "account.tfstate"
    encrypt      = true
    use_lockfile = true
  }
}

provider "aws" {
  region = local.settings.region

  default_tags {
    tags = { project = "energy-cloud", lifetime = "account" }
  }
}

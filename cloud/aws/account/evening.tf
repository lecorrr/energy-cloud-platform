# The pipeline of one repository on GitHub, and nobody else, can start an evening. It has no key that could be stolen.

data "aws_caller_identity" "current" {}

# An account can have only one of these, and other projects may use it too. cloud/account.sh makes it if it is missing.
data "aws_iam_openid_connect_provider" "github" {
  url = "https://token.actions.githubusercontent.com"
}

resource "aws_iam_role" "evening" {
  name        = "energy-cloud-evening"
  description = "GitHub starts and ends an evening with it"

  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect    = "Allow"
      Principal = { Federated = data.aws_iam_openid_connect_provider.github.arn }
      Action    = "sts:AssumeRoleWithWebIdentity"
      Condition = {
        StringEquals = {
          "token.actions.githubusercontent.com:aud" = "sts.amazonaws.com"
          # Only a job in this environment gets that name, and only the main branch gets into the environment.
          "token.actions.githubusercontent.com:sub" = "repo:${var.repository}:environment:aws"
        }
      }
    }]
  })
}

locals {
  bucket = "arn:aws:s3:::energy-cloud-${data.aws_caller_identity.current.account_id}"
}

resource "aws_iam_role_policy" "evening" {
  name = "evening"
  role = aws_iam_role.evening.name

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      # Whole services, but in one region, and nothing here lets it give rights to anybody.
      {
        Sid       = "Everything"
        Effect    = "Allow"
        Action    = ["ec2:*", "ecr:*", "eks:*", "elasticloadbalancing:*"]
        Resource  = "*"
        Condition = { StringEquals = { "aws:RequestedRegion" = local.settings.region } }
      },
      # Whoever gets hold of this role cannot start anything large with it. A cluster still could, up to the quota.
      {
        Sid       = "NothingLarge"
        Effect    = "Deny"
        Action    = "ec2:RunInstances"
        Resource  = "arn:aws:ec2:*:*:instance/*"
        Condition = { StringNotEquals = { "ec2:InstanceType" = local.settings.machine_types } }
      },
      # Other projects live in this account too. The scripts touch only what has the tag of an evening or, if the cluster
      # has made it, the name of the cluster. This holds them to it.
      {
        Sid    = "NothingOfOthers"
        Effect = "Deny"
        Action = [
          "ec2:DeleteVolume",
          "ec2:ModifyInstanceAttribute",
          "ec2:RebootInstances",
          "ec2:ReleaseAddress",
          "ec2:StopInstances",
          "ec2:TerminateInstances",
        ]
        Resource = "*"
        Condition = {
          StringNotEquals = {
            "aws:ResourceTag/lifetime"             = "evening"
            "aws:ResourceTag/eks:eks-cluster-name" = "energy-cloud"
          }
        }
      },
      {
        Sid      = "WhoItIs"
        Effect   = "Allow"
        Action   = "iam:GetRole"
        Resource = [aws_iam_role.cluster.arn, aws_iam_role.evening.arn, aws_iam_role.machine.arn]
      },
      {
        Sid       = "RolesForTheCluster"
        Effect    = "Allow"
        Action    = "iam:PassRole"
        Resource  = [aws_iam_role.cluster.arn, aws_iam_role.machine.arn]
        Condition = { StringEquals = { "iam:PassedToService" = ["ec2.amazonaws.com", "eks.amazonaws.com"] } }
      },
      {
        Sid      = "TheFirstUseOfAService"
        Effect   = "Allow"
        Action   = "iam:CreateServiceLinkedRole"
        Resource = "arn:aws:iam::*:role/aws-service-role/*"
        Condition = {
          StringLike = { "iam:AWSServiceName" = ["eks*.amazonaws.com", "elasticloadbalancing.amazonaws.com"] }
        }
      },
      {
        Sid    = "Questions"
        Effect = "Allow"
        Action = [
          "cloudwatch:GetMetricStatistics",
          "freetier:GetAccountPlanState",
          "pricing:GetProducts",
          "servicequotas:GetServiceQuota",
          "ssm:GetParameter",
        ]
        Resource = "*"
      },
      {
        Sid      = "Bucket"
        Effect   = "Allow"
        Action   = "s3:ListBucket"
        Resource = local.bucket
      },
      {
        Sid      = "StateOfTheCluster"
        Effect   = "Allow"
        Action   = ["s3:DeleteObject", "s3:GetObject", "s3:PutObject"]
        Resource = ["${local.bucket}/cluster.tfstate", "${local.bucket}/cluster.tfstate.tflock"]
      },
    ]
  })
}

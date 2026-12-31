# EKS Auto Mode: Amazon runs the network, the disks, the load balancer and the machines. Which machines there are is
# still ours to say, see deploy/platform/machines.

data "aws_iam_role" "cluster" {
  name = "${local.name}-cluster"
}

data "aws_iam_role" "machine" {
  name = "${local.name}-machine"
}

resource "aws_eks_cluster" "evening" {
  name     = local.name
  version  = local.settings.kubernetes
  role_arn = data.aws_iam_role.cluster.arn

  bootstrap_self_managed_addons = false

  access_config {
    authentication_mode                         = "API"
    bootstrap_cluster_creator_admin_permissions = false
  }

  compute_config {
    enabled = true
  }

  kubernetes_network_config {
    service_ipv4_cidr = "172.20.0.0/16"

    elastic_load_balancing {
      enabled = true
    }
  }

  storage_config {
    block_storage {
      enabled = true
    }
  }

  # The other kind goes on after 14 months for six times the price.
  upgrade_policy {
    support_type = "STANDARD"
  }

  vpc_config {
    subnet_ids              = [for subnet in aws_subnet.api : subnet.id]
    endpoint_private_access = true
    endpoint_public_access  = true
    public_access_cidrs     = [var.caller]
  }
}

# Whoever runs this may do everything in the cluster, and nobody else anything.
data "aws_caller_identity" "current" {}

data "aws_iam_session_context" "current" {
  arn = data.aws_caller_identity.current.arn
}

resource "aws_eks_access_entry" "administrator" {
  cluster_name  = aws_eks_cluster.evening.name
  principal_arn = data.aws_iam_session_context.current.issuer_arn
}

resource "aws_eks_access_policy_association" "administrator" {
  cluster_name  = aws_eks_cluster.evening.name
  principal_arn = aws_eks_access_entry.administrator.principal_arn
  policy_arn    = "arn:aws:eks::aws:cluster-access-policy/AmazonEKSClusterAdminPolicy"

  access_scope {
    type = "cluster"
  }
}

resource "aws_eks_access_entry" "machine" {
  cluster_name  = aws_eks_cluster.evening.name
  principal_arn = data.aws_iam_role.machine.arn
  type          = "EC2"
}

resource "aws_eks_access_policy_association" "machine" {
  cluster_name  = aws_eks_cluster.evening.name
  principal_arn = aws_eks_access_entry.machine.principal_arn
  policy_arn    = "arn:aws:eks::aws:cluster-access-policy/AmazonEKSAutoNodePolicy"

  access_scope {
    type = "cluster"
  }
}

resource "aws_ecr_repository" "image" {
  for_each = toset(["api", "notifier", "schema"])

  name                 = "${local.name}/${each.key}"
  image_tag_mutability = "IMMUTABLE"
  # They go with the evening. What they were built from is in Git.
  force_delete = true

  image_scanning_configuration {
    scan_on_push = true
  }
}

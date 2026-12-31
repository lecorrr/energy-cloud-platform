output "address" {
  description = "Where the Kubernetes API answers"
  value       = aws_eks_cluster.evening.endpoint
}

output "authority" {
  description = "Who has signed the certificate of the Kubernetes API"
  value       = aws_eks_cluster.evening.certificate_authority[0].data
}

output "registry" {
  description = "Where the images go"
  value       = trimsuffix(aws_ecr_repository.image["api"].repository_url, "/api")
}

output "outside" {
  description = "The public address of the outside world"
  value       = aws_instance.outside.public_ip
}

# The rest is what two of our charts have to know, and nobody knew before this cluster was made.

output "machines" {
  description = "For deploy/platform/machines"
  value = {
    types = local.settings.machine_types
    aws = {
      role          = data.aws_iam_role.machine.name
      subnets       = [for subnet in aws_subnet.machines : subnet.id]
      securityGroup = aws_eks_cluster.evening.vpc_config[0].cluster_security_group_id
    }
  }
}

output "energy" {
  description = "For deploy/energy"
  value = {
    push = {
      url  = "http://${aws_instance.outside.private_ip}:8080"
      cidr = "${aws_instance.outside.private_ip}/32"
    }
    # A policy here sees the address of the service, and the database asks the service.
    kubernetesApi = {
      cidrs = concat(
        ["${cidrhost(aws_eks_cluster.evening.kubernetes_network_config[0].service_ipv4_cidr, 1)}/32"],
        [for subnet in aws_subnet.api : subnet.cidr_block],
      )
    }
    # Every machine looks up names by itself. There are no pods for it that a policy could allow.
    dns = { cidr = "${cidrhost(aws_eks_cluster.evening.kubernetes_network_config[0].service_ipv4_cidr, 10)}/32" }
  }
}

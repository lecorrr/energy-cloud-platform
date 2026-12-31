# Amazon is never asked. All its answers are invented, and the question is only who could reach what.
mock_provider "aws" {
  mock_data "aws_availability_zones" {
    defaults = { names = ["eu-central-1c", "eu-central-1a", "eu-central-1b", "eu-central-1d"] }
  }

  mock_data "aws_caller_identity" {
    defaults = { arn = "arn:aws:sts::123456789012:assumed-role/whoever-runs-this/session" }
  }

  mock_data "aws_iam_role" {
    defaults = { arn = "arn:aws:iam::123456789012:role/some-role" }
  }

  mock_data "aws_iam_session_context" {
    defaults = { issuer_arn = "arn:aws:iam::123456789012:role/whoever-runs-this" }
  }

  mock_resource "aws_eks_cluster" {
    defaults = { certificate_authority = [{ data = "aW52ZW50ZWQ=" }] }
  }

  mock_resource "aws_ecr_repository" {
    defaults = { repository_url = "123456789012.dkr.ecr.eu-central-1.amazonaws.com/energy-cloud/api" }
  }

  mock_resource "aws_instance" {
    defaults = { private_ip = "10.20.0.7", public_ip = "192.0.2.7" }
  }
}

variables {
  caller  = "203.0.113.7/32"
  ssh_key = "ssh-ed25519 invented"
}

run "doors" {
  assert {
    condition     = aws_eks_cluster.evening.vpc_config[0].public_access_cidrs == toset(["203.0.113.7/32"])
    error_message = "Somebody else can talk to the Kubernetes API."
  }

  assert {
    condition     = aws_vpc_security_group_ingress_rule.caller.cidr_ipv4 == "203.0.113.7/32"
    error_message = "Somebody else can knock at the machine of the outside world."
  }

  assert {
    condition     = aws_vpc_security_group_ingress_rule.messages.cidr_ipv4 == null
    error_message = "The push service listens to more than our cluster."
  }

  # A machine in a subnet without this has no address on the internet.
  assert {
    condition     = alltrue([for subnet in aws_subnet.machines : !coalesce(subnet.map_public_ip_on_launch, false)])
    error_message = "The machines of the cluster are on the internet."
  }

  assert {
    condition     = keys(aws_subnet.machines) == ["eu-central-1a", "eu-central-1b", "eu-central-1c"]
    error_message = "The database needs three zones."
  }

  assert {
    condition     = output.registry == "123456789012.dkr.ecr.eu-central-1.amazonaws.com/energy-cloud"
    error_message = "cloud/up.sh puts the name of the image behind this address."
  }

  assert {
    condition = output.energy == {
      push          = { url = "http://10.20.0.7:8080", cidr = "10.20.0.7/32" }
      kubernetesApi = { cidrs = ["172.20.0.1/32", "10.20.8.0/28", "10.20.8.16/28", "10.20.8.32/28"] }
      dns           = { cidr = "172.20.0.10/32" }
    }
    error_message = "The network policies would let our services go somewhere else."
  }
}

run "everybody" {
  command = plan

  variables {
    caller = "0.0.0.0/0"
  }

  expect_failures = [var.caller]
}

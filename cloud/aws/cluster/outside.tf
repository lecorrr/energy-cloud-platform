# The grid operator, the push service and the phones have a machine of their own, which is not part of the cluster. They
# reach the platform through its public address, and it reaches them on one port.

data "aws_ssm_parameter" "ubuntu" {
  name = "/aws/service/canonical/ubuntu/server/24.04/stable/current/amd64/hvm/ebs-gp3/ami-id"
}

resource "aws_key_pair" "outside" {
  key_name   = "${local.name}-outside"
  public_key = var.ssh_key
}

resource "aws_security_group" "outside" {
  name        = "${local.name}-outside"
  description = "The outside world: messages from the cluster, and whoever plays the evening"
  vpc_id      = aws_vpc.evening.id
}

resource "aws_vpc_security_group_ingress_rule" "messages" {
  security_group_id            = aws_security_group.outside.id
  description                  = "The notifier sends its messages"
  ip_protocol                  = "tcp"
  from_port                    = 8080
  to_port                      = 8080
  referenced_security_group_id = aws_eks_cluster.evening.vpc_config[0].cluster_security_group_id
}

resource "aws_vpc_security_group_ingress_rule" "caller" {
  security_group_id = aws_security_group.outside.id
  description       = "SSH for whoever runs the evening"
  ip_protocol       = "tcp"
  from_port         = 22
  to_port           = 22
  cidr_ipv4         = var.caller
}

resource "aws_vpc_security_group_egress_rule" "everywhere" {
  security_group_id = aws_security_group.outside.id
  description       = "The platform, and the packages of Ubuntu"
  ip_protocol       = "-1"
  cidr_ipv4         = "0.0.0.0/0"
}

resource "aws_instance" "outside" {
  ami                         = nonsensitive(data.aws_ssm_parameter.ubuntu.value)
  instance_type               = local.settings.machine_types[0]
  subnet_id                   = aws_subnet.public[keys(local.zones)[0]].id
  associate_public_ip_address = true
  vpc_security_group_ids      = [aws_security_group.outside.id]
  key_name                    = aws_key_pair.outside.key_name
  user_data                   = file("${path.module}/../../outside.yaml")

  metadata_options {
    http_tokens = "required"
  }

  root_block_device {
    volume_type = "gp3"
    volume_size = 16
    encrypted   = true
    tags        = local.tags
  }

  tags = { Name = "${local.name}-outside" }

  # A newer image of Ubuntu is no reason to make the machine again in the middle of an evening.
  lifecycle {
    ignore_changes = [ami]
  }

  depends_on = [aws_route_table_association.public]
}

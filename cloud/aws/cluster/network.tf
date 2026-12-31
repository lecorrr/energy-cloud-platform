# Three zones. The load balancer and the outside world are in the public subnets, everything of ours is in the private ones.

data "aws_availability_zones" "all" {
  state = "available"

  filter {
    name   = "opt-in-status"
    values = ["opt-in-not-required"]
  }
}

locals {
  network = "10.20.0.0/16"
  zones   = { for number, zone in slice(sort(data.aws_availability_zones.all.names), 0, 3) : zone => number }
}

resource "aws_vpc" "evening" {
  cidr_block           = local.network
  enable_dns_hostnames = true

  tags = { Name = local.name }
}

# Every network comes with a group that lets its members talk to each other. Without rules nobody can use it by mistake.
resource "aws_default_security_group" "nobody" {
  vpc_id = aws_vpc.evening.id
}

resource "aws_internet_gateway" "evening" {
  vpc_id = aws_vpc.evening.id
}

resource "aws_subnet" "public" {
  for_each = local.zones

  vpc_id            = aws_vpc.evening.id
  availability_zone = each.key
  cidr_block        = cidrsubnet(local.network, 8, each.value)

  tags = { Name = "${local.name}-public-${each.key}", "kubernetes.io/role/elb" = "1" }
}

# Every pod has an address of its own out of these.
resource "aws_subnet" "machines" {
  for_each = local.zones

  vpc_id            = aws_vpc.evening.id
  availability_zone = each.key
  cidr_block        = cidrsubnet(local.network, 4, each.value + 1)

  tags = { Name = "${local.name}-machines-${each.key}", "kubernetes.io/role/internal-elb" = "1" }
}

# The Kubernetes API answers from here. By itself, so that a network policy can allow it and nothing else.
resource "aws_subnet" "api" {
  for_each = local.zones

  vpc_id            = aws_vpc.evening.id
  availability_zone = each.key
  cidr_block        = cidrsubnet(local.network, 12, 128 + each.value)

  tags = { Name = "${local.name}-api-${each.key}" }
}

# One for all three zones. If its zone fails, the others lose the way to the internet, which our services do not need.
resource "aws_nat_gateway" "evening" {
  allocation_id = aws_eip.nat.id
  subnet_id     = aws_subnet.public[keys(local.zones)[0]].id

  depends_on = [aws_internet_gateway.evening]
}

resource "aws_eip" "nat" {
  domain = "vpc"
}

resource "aws_route_table" "public" {
  vpc_id = aws_vpc.evening.id

  route {
    cidr_block = "0.0.0.0/0"
    gateway_id = aws_internet_gateway.evening.id
  }
}

resource "aws_route_table" "private" {
  vpc_id = aws_vpc.evening.id

  route {
    cidr_block     = "0.0.0.0/0"
    nat_gateway_id = aws_nat_gateway.evening.id
  }
}

resource "aws_route_table_association" "public" {
  for_each = local.zones

  subnet_id      = aws_subnet.public[each.key].id
  route_table_id = aws_route_table.public.id
}

resource "aws_route_table_association" "machines" {
  for_each = local.zones

  subnet_id      = aws_subnet.machines[each.key].id
  route_table_id = aws_route_table.private.id
}

resource "aws_route_table_association" "api" {
  for_each = local.zones

  subnet_id      = aws_subnet.api[each.key].id
  route_table_id = aws_route_table.private.id
}

# The registry keeps its layers in S3. This way is free, and the one through the NAT gateway costs by the gigabyte.
resource "aws_vpc_endpoint" "s3" {
  vpc_id          = aws_vpc.evening.id
  service_name    = "com.amazonaws.${local.settings.region}.s3"
  route_table_ids = [aws_route_table.private.id]
}

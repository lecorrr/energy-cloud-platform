variable "caller" {
  description = "Whoever runs this, as an address with /32. Nobody else can talk to the cluster's API or to the outside world"
  type        = string

  validation {
    condition     = can(cidrhost(var.caller, 0)) && endswith(var.caller, "/32")
    error_message = "It has to be one address, such as 203.0.113.7/32."
  }
}

variable "ssh_key" {
  description = "The public half of the key that opens the outside world's machine. cloud/up.sh makes a pair for each evening"
  type        = string
}

locals {
  # The same for everything in this cloud. The scripts read it too.
  settings = jsondecode(file("${path.module}/../settings.json"))

  name = "energy-cloud"
  tags = { project = "energy-cloud", lifetime = "evening" }
}

data "azurerm_resource_group" "evening" {
  name = "${local.name}-evening"
}

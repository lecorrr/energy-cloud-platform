variable "state" {
  description = "The storage account with the state of Terraform"
  type        = string
}

variable "repository" {
  description = "The repository on GitHub whose pipeline may start an evening, as owner@number/name@number"
  type        = string

  # GitHub puts the numbers into its tokens so that whoever takes over a name that became free gets nothing with it.
  validation {
    condition     = can(regex("^[\\w.-]+@\\d+/[\\w.-]+@\\d+$", var.repository))
    error_message = "Write it as owner@number/name@number. cloud/account.sh asks GitHub for the numbers."
  }
}

variable "alarm_email" {
  description = "Who hears about it when a month costs more than it should"
  type        = string
}

variable "month_usd" {
  description = "What a month may cost before credits"
  type        = number
  default     = 10
}

locals {
  # The same for everything in this cloud. The scripts read it too.
  settings = jsondecode(file("${path.module}/../settings.json"))

  name = "energy-cloud"
  tags = { project = "energy-cloud", lifetime = "account" }
}

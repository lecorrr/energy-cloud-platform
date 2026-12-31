terraform {
  required_version = ">= 1.15"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 5.16"
    }
  }

  # The storage account has a name of its own in every subscription, so cloud/azure/cloud.sh fills in the rest.
  backend "azurerm" {
    container_name   = "account"
    key              = "account.tfstate"
    use_azuread_auth = true
  }
}

provider "azurerm" {
  # A new subscription knows hardly any service yet.
  resource_provider_registrations = "none"
  resource_providers_to_register = [
    "Microsoft.Compute",
    "Microsoft.Consumption",
    "Microsoft.ContainerRegistry",
    "Microsoft.ContainerService",
    "Microsoft.ManagedIdentity",
    "Microsoft.Network",
    "Microsoft.Storage",
  ]

  features {}
}

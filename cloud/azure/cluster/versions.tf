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
    container_name   = "cluster"
    key              = "cluster.tfstate"
    use_azuread_auth = true
  }
}

provider "azurerm" {
  # cloud/azure/account has done that, and the pipeline may not.
  resource_provider_registrations = "none"

  features {}
}

# Microsoft is never asked. All its answers are invented, and the question is only who could reach what.
mock_provider "azurerm" {
  mock_data "azurerm_client_config" {
    defaults = {
      subscription_id = "00000000-0000-0000-0000-000000000001"
      tenant_id       = "00000000-0000-0000-0000-000000000002"
    }
  }

  mock_data "azurerm_resource_group" {
    defaults = { name = "energy-cloud-evening" }
  }

  mock_data "azurerm_user_assigned_identity" {
    defaults = {
      id           = "/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/energy-cloud/providers/Microsoft.ManagedIdentity/userAssignedIdentities/invented"
      client_id    = "00000000-0000-0000-0000-000000000003"
      principal_id = "00000000-0000-0000-0000-000000000004"
    }
  }

  mock_resource "azurerm_subnet" {
    defaults = { id = "/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/energy-cloud-evening/providers/Microsoft.Network/virtualNetworks/energy-cloud/subnets/invented" }
  }

  mock_resource "azurerm_public_ip" {
    defaults = { id = "/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/energy-cloud-evening/providers/Microsoft.Network/publicIPAddresses/invented" }
  }

  mock_resource "azurerm_network_security_group" {
    defaults = { id = "/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/energy-cloud-evening/providers/Microsoft.Network/networkSecurityGroups/invented" }
  }

  mock_resource "azurerm_network_interface" {
    defaults = {
      id                 = "/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/energy-cloud-evening/providers/Microsoft.Network/networkInterfaces/invented"
      private_ip_address = "10.30.0.4"
    }
  }

  mock_resource "azurerm_container_registry" {
    defaults = { login_server = "invented.azurecr.io" }
  }

  mock_resource "azurerm_kubernetes_cluster" {
    defaults = {
      fqdn        = "invented.hcp.polandcentral.azmk8s.io"
      kube_config = [{ cluster_ca_certificate = "aW52ZW50ZWQ=" }]
    }
  }
}

variables {
  caller = "203.0.113.7/32"
  # Nobody has the other half of it.
  ssh_key = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIAABAgMEBQYHCAkKCwwNDg8QERITFBUWFxgZGhscHR4f invented"
}

run "doors" {
  assert {
    condition     = azurerm_kubernetes_cluster.evening.api_server_access_profile[0].authorized_ip_ranges == toset(["203.0.113.7/32"])
    error_message = "Somebody else can talk to the Kubernetes API."
  }

  assert {
    condition     = azurerm_kubernetes_cluster.evening.local_account_disabled
    error_message = "There is a certificate that opens the cluster and that nobody can take back."
  }

  assert {
    condition = {
      for name, rule in azurerm_network_security_rule.outside :
      name => "${rule.source_address_prefix} ${rule.destination_port_range}" if rule.access == "Allow"
    } == { caller = "203.0.113.7/32 22", messages = "10.30.16.0/20 8080" }
    error_message = "Somebody else can knock at the machine of the outside world."
  }

  assert {
    condition     = azurerm_network_security_rule.outside["others"].access == "Deny" && azurerm_network_security_rule.outside["others"].source_address_prefix == "*"
    error_message = "Azure lets everybody in the same network in unless somebody says no."
  }

  assert {
    condition     = output.registry == "invented.azurecr.io/energy-cloud"
    error_message = "cloud/up.sh puts the name of the image behind this address."
  }

  assert {
    condition = output.energy == {
      push          = { url = "http://10.30.0.4:8080", cidr = "10.30.0.4/32" }
      kubernetesApi = { cidrs = tolist(["10.30.8.0/28"]) }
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

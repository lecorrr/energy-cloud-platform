# One network with three parts: the machines of the cluster, the Kubernetes API, and the outside world. Pods have addresses
# of their own that this network does not know. Whoever they talk to outside of the cluster sees their machine.

resource "azurerm_virtual_network" "evening" {
  name                = local.name
  resource_group_name = data.azurerm_resource_group.evening.name
  location            = local.settings.region
  address_space       = ["10.30.0.0/16"]
  tags                = local.tags
}

resource "azurerm_subnet" "machines" {
  name                 = "machines"
  resource_group_name  = data.azurerm_resource_group.evening.name
  virtual_network_name = azurerm_virtual_network.evening.name
  address_prefixes     = ["10.30.16.0/20"]
}

# The Kubernetes API answers from here. By itself, so that a network policy can allow it and nothing else.
resource "azurerm_subnet" "api" {
  name                 = "api"
  resource_group_name  = data.azurerm_resource_group.evening.name
  virtual_network_name = azurerm_virtual_network.evening.name
  address_prefixes     = ["10.30.8.0/28"]

  delegation {
    name = "aks"

    service_delegation {
      name    = "Microsoft.ContainerService/managedClusters"
      actions = ["Microsoft.Network/virtualNetworks/subnets/join/action"]
    }
  }
}

resource "azurerm_subnet" "outside" {
  name                 = "outside"
  resource_group_name  = data.azurerm_resource_group.evening.name
  virtual_network_name = azurerm_virtual_network.evening.name
  address_prefixes     = ["10.30.0.0/28"]
}

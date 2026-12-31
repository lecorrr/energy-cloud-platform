# The grid operator, the push service and the phones have a machine of their own, which is not part of the cluster. They
# reach the platform through its public address, and it reaches them on one port.

resource "azurerm_public_ip" "outside" {
  name                = "${local.name}-outside"
  resource_group_name = data.azurerm_resource_group.evening.name
  location            = local.settings.region
  sku                 = "Standard"
  allocation_method   = "Static"
  tags                = local.tags
}

resource "azurerm_network_security_group" "outside" {
  name                = "${local.name}-outside"
  resource_group_name = data.azurerm_resource_group.evening.name
  location            = local.settings.region
  tags                = local.tags
}

resource "azurerm_network_security_rule" "outside" {
  for_each = {
    messages = { priority = 100, from = azurerm_subnet.machines.address_prefixes[0], port = 8080, access = "Allow" }
    caller   = { priority = 110, from = var.caller, port = 22, access = "Allow" }
    # Azure would let everybody else in the same network in.
    others = { priority = 120, from = "*", port = "*", access = "Deny" }
  }

  name                        = each.key
  resource_group_name         = data.azurerm_resource_group.evening.name
  network_security_group_name = azurerm_network_security_group.outside.name
  direction                   = "Inbound"
  priority                    = each.value.priority
  access                      = each.value.access
  protocol                    = "*"
  source_address_prefix       = each.value.from
  source_port_range           = "*"
  destination_address_prefix  = "*"
  destination_port_range      = each.value.port
}

resource "azurerm_network_interface" "outside" {
  name                = "${local.name}-outside"
  resource_group_name = data.azurerm_resource_group.evening.name
  location            = local.settings.region
  tags                = local.tags

  ip_configuration {
    name                          = "outside"
    subnet_id                     = azurerm_subnet.outside.id
    private_ip_address_allocation = "Dynamic"
    public_ip_address_id          = azurerm_public_ip.outside.id
  }
}

resource "azurerm_network_interface_security_group_association" "outside" {
  network_interface_id      = azurerm_network_interface.outside.id
  network_security_group_id = azurerm_network_security_group.outside.id
}

resource "azurerm_linux_virtual_machine" "outside" {
  name                  = "${local.name}-outside"
  resource_group_name   = data.azurerm_resource_group.evening.name
  location              = local.settings.region
  size                  = local.settings.machine_types[0]
  network_interface_ids = [azurerm_network_interface.outside.id]
  admin_username        = "ubuntu"
  custom_data           = filebase64("${path.module}/../../outside.yaml")
  tags                  = local.tags

  admin_ssh_key {
    username   = "ubuntu"
    public_key = var.ssh_key
  }

  os_disk {
    caching              = "ReadWrite"
    storage_account_type = "StandardSSD_LRS"
  }

  source_image_reference {
    publisher = "Canonical"
    offer     = "ubuntu-24_04-lts"
    sku       = "server"
    version   = "latest"
  }

  depends_on = [azurerm_network_interface_security_group_association.outside]
}

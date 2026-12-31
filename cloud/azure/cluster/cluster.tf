# AKS with one machine for the system. All others come and go with node auto-provisioning, which is the same Karpenter
# that Amazon runs in EKS Auto Mode. Which machines there may be is in deploy/platform/machines.

data "azurerm_client_config" "current" {}

data "azurerm_user_assigned_identity" "cluster" {
  name                = "${local.name}-cluster"
  resource_group_name = local.name
}

data "azurerm_user_assigned_identity" "machine" {
  name                = "${local.name}-machine"
  resource_group_name = local.name
}

resource "azurerm_kubernetes_cluster" "evening" {
  name                = local.name
  resource_group_name = data.azurerm_resource_group.evening.name
  location            = local.settings.region
  dns_prefix          = local.name
  kubernetes_version  = local.settings.kubernetes
  sku_tier            = "Free"
  tags                = local.tags

  # Azure puts everything in here that the cluster makes by itself, and deletes it with the cluster.
  node_resource_group = "${local.name}-machines"

  # Whoever signs in is somebody in Entra ID, and Azure says what they may do. There is no other way in.
  local_account_disabled = true

  azure_active_directory_role_based_access_control {
    tenant_id          = data.azurerm_client_config.current.tenant_id
    azure_rbac_enabled = true
  }

  api_server_access_profile {
    authorized_ip_ranges                = [var.caller]
    virtual_network_integration_enabled = true
    subnet_id                           = azurerm_subnet.api.id
  }

  identity {
    type         = "UserAssigned"
    identity_ids = [data.azurerm_user_assigned_identity.cluster.id]
  }

  kubelet_identity {
    client_id                 = data.azurerm_user_assigned_identity.machine.client_id
    object_id                 = data.azurerm_user_assigned_identity.machine.principal_id
    user_assigned_identity_id = data.azurerm_user_assigned_identity.machine.id
  }

  default_node_pool {
    name                         = "system"
    vm_size                      = local.settings.machine_types[0]
    node_count                   = 1
    vnet_subnet_id               = azurerm_subnet.machines.id
    only_critical_addons_enabled = true
    node_labels                  = { pool = "system" }
    os_disk_size_gb              = 32
    tags                         = local.tags

    upgrade_settings {
      max_surge = "1"
    }
  }

  node_provisioning_profile {
    mode               = "Auto"
    default_node_pools = "None"
  }

  network_profile {
    network_plugin      = "azure"
    network_plugin_mode = "overlay"
    network_data_plane  = "cilium"
    network_policy      = "cilium"
    load_balancer_sku   = "standard"
    pod_cidr            = "10.244.0.0/16"
    service_cidr        = "172.20.0.0/16"
    dns_service_ip      = "172.20.0.10"
  }

  # The database needs disks. These two need room on the machine of the system.
  storage_profile {
    disk_driver_enabled = true
    file_driver_enabled = false
  }
}

resource "azurerm_container_registry" "evening" {
  # All registries of the world share these names.
  name                = "energycloud${substr(sha256(data.azurerm_client_config.current.subscription_id), 0, 12)}"
  resource_group_name = data.azurerm_resource_group.evening.name
  location            = local.settings.region
  sku                 = "Basic"
  admin_enabled       = false
  tags                = local.tags
}

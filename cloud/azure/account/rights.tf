# Who may do what, and where. Nobody here may give anybody else a right.

data "azurerm_subscription" "current" {}

data "azurerm_client_config" "current" {}

data "azurerm_storage_account" "state" {
  name                = var.state
  resource_group_name = data.azurerm_resource_group.always.name
}

resource "azurerm_role_assignment" "pipeline" {
  for_each = {
    # Everything that an evening consists of, but only in its own group.
    "Contributor"                                 = azurerm_resource_group.evening.id
    "Azure Kubernetes Service RBAC Cluster Admin" = azurerm_resource_group.evening.id
    # To see quotas, and whatever is left over.
    "Reader" = data.azurerm_subscription.current.id
    # The state of the cluster. That of this directory is in another container.
    "Storage Blob Data Contributor" = "${data.azurerm_storage_account.state.id}/blobServices/default/containers/cluster"
  }

  principal_id         = azurerm_user_assigned_identity.evening.principal_id
  principal_type       = "ServicePrincipal"
  role_definition_name = each.key
  scope                = each.value
}

# To make a cluster that is one of these two, somebody has to be allowed to use them.
resource "azurerm_role_assignment" "use" {
  for_each = {
    "the pipeline, as the cluster"  = [azurerm_user_assigned_identity.evening, azurerm_user_assigned_identity.cluster]
    "the pipeline, as its machines" = [azurerm_user_assigned_identity.evening, azurerm_user_assigned_identity.machine]
    "the cluster, as its machines"  = [azurerm_user_assigned_identity.cluster, azurerm_user_assigned_identity.machine]
  }

  principal_id         = each.value[0].principal_id
  principal_type       = "ServicePrincipal"
  role_definition_name = "Managed Identity Operator"
  scope                = each.value[1].id
  description          = each.key
}

resource "azurerm_role_assignment" "cluster" {
  principal_id         = azurerm_user_assigned_identity.cluster.principal_id
  principal_type       = "ServicePrincipal"
  role_definition_name = "Network Contributor"
  scope                = azurerm_resource_group.evening.id
  description          = "New machines and the API need addresses in the network of the evening"
}

resource "azurerm_role_assignment" "machine" {
  principal_id         = azurerm_user_assigned_identity.machine.principal_id
  principal_type       = "ServicePrincipal"
  role_definition_name = "AcrPull"
  scope                = azurerm_resource_group.evening.id
  description          = "Machines pull images"
}

# Whoever applies this directory can also run an evening from the desk.
resource "azurerm_role_assignment" "owner" {
  principal_id         = data.azurerm_client_config.current.object_id
  role_definition_name = "Azure Kubernetes Service RBAC Cluster Admin"
  scope                = azurerm_resource_group.evening.id
}

# Microsoft is never asked. Its answers are invented, and the question is what we would let the pipeline do.
mock_provider "azurerm" {
  mock_data "azurerm_subscription" {
    defaults = { id = "/subscriptions/00000000-0000-0000-0000-000000000001" }
  }

  mock_data "azurerm_client_config" {
    defaults = { object_id = "00000000-0000-0000-0000-000000000002" }
  }

  mock_data "azurerm_resource_group" {
    defaults = { name = "energy-cloud" }
  }

  mock_data "azurerm_storage_account" {
    defaults = { id = "/subscriptions/00000000-0000-0000-0000-000000000001/state" }
  }

  mock_resource "azurerm_resource_group" {
    defaults = { id = "/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/energy-cloud-evening" }
  }

  mock_resource "azurerm_user_assigned_identity" {
    defaults = {
      id           = "/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/energy-cloud/providers/Microsoft.ManagedIdentity/userAssignedIdentities/invented"
      principal_id = "00000000-0000-0000-0000-000000000003"
    }
  }
}

variables {
  state       = "energycloudinvented"
  repository  = "somebody@1/a-repository@2"
  alarm_email = "somebody@example.com"
}

run "rights" {
  assert {
    condition     = azurerm_federated_identity_credential.github.subject == "repo:somebody@1/a-repository@2:environment:azure"
    error_message = "Somebody other than a job of this repository in the environment azure can start an evening."
  }

  # Whoever may assign roles can give themselves every other right.
  assert {
    condition = keys(azurerm_role_assignment.pipeline) == [
      "Azure Kubernetes Service RBAC Cluster Admin",
      "Contributor",
      "Reader",
      "Storage Blob Data Contributor",
    ]
    error_message = "The pipeline has got a role that an evening does not need."
  }

  assert {
    condition = alltrue([
      for role in ["Contributor", "Azure Kubernetes Service RBAC Cluster Admin"] :
      endswith(azurerm_role_assignment.pipeline[role].scope, "/resourceGroups/energy-cloud-evening")
    ])
    error_message = "The pipeline can change more than what belongs to an evening."
  }

  assert {
    condition     = endswith(azurerm_role_assignment.pipeline["Storage Blob Data Contributor"].scope, "/containers/cluster")
    error_message = "The pipeline can write the state that its own rights are made from."
  }
}

run "names_can_be_given_away" {
  command = plan

  variables {
    repository = "somebody/a-repository"
  }

  expect_failures = [var.repository]
}

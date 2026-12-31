# Two resource groups, and neither costs anything. This one stays as it is. cloud/account.sh has made it, because the
# state of Terraform is in it too.
data "azurerm_resource_group" "always" {
  name = local.name
}

# In here everything comes and goes with an evening. It is the only place where the pipeline can make anything.
resource "azurerm_resource_group" "evening" {
  name     = "${local.name}-evening"
  location = local.settings.region
  tags     = local.tags
}

# The pipeline of one repository on GitHub, and nobody else, can start an evening. It has no key that could be stolen.
resource "azurerm_user_assigned_identity" "evening" {
  name                = "${local.name}-evening"
  resource_group_name = data.azurerm_resource_group.always.name
  location            = local.settings.region
  tags                = local.tags
}

resource "azurerm_federated_identity_credential" "github" {
  name                      = "github"
  user_assigned_identity_id = azurerm_user_assigned_identity.evening.id
  issuer                    = "https://token.actions.githubusercontent.com"
  audience                  = ["api://AzureADTokenExchange"]
  # Only a job in this environment gets that name, and only the main branch gets into the environment.
  subject = "repo:${var.repository}:environment:azure"
}

# Who the cluster and its machines are. They stay here between two evenings, so the pipeline can use them and never has
# to be able to give anybody a right.
resource "azurerm_user_assigned_identity" "cluster" {
  name                = "${local.name}-cluster"
  resource_group_name = data.azurerm_resource_group.always.name
  location            = local.settings.region
  tags                = local.tags
}

resource "azurerm_user_assigned_identity" "machine" {
  name                = "${local.name}-machine"
  resource_group_name = data.azurerm_resource_group.always.name
  location            = local.settings.region
  tags                = local.tags
}

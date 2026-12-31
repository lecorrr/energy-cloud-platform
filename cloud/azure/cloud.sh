# shellcheck shell=bash
# What is different in Azure. cloud/common.sh sources it, and cloud/aws/cloud.sh has the same names in it.
: "${name:?}" "${region:?}"
ARM_SUBSCRIPTION_ID=$(az account show --query id --output tsv) || fail "Azure does not know who you are. Sign in: az login"
export ARM_SUBSCRIPTION_ID

# All storage accounts of the world share their names.
storage=energycloud$(printf '%s' "$ARM_SUBSCRIPTION_ID" | sha256sum | cut -c1-12)
# shellcheck disable=SC2034 # cloud/common.sh uses it.
state_is_in=("-backend-config=storage_account_name=$storage")
export TF_VAR_state=$storage

# What the token of kubectl looks like, see cloud/token.sh. The number is that of AKS in every subscription.
token() {
    az account get-access-token --scope 6dae42f8-4368-4678-94ff-3960e28e3630/.default --output json --query \
        "{apiVersion: 'client.authentication.k8s.io/v1', kind: 'ExecCredential', status: {token: accessToken}}"
}

registry_login() { az acr login --name "${1%%.*}" > /dev/null; }

# A place for the state of Terraform. Being the owner of a subscription does not yet mean that one can read what is in
# its storage.
prepare_account() {
    az provider register --namespace Microsoft.Storage --wait
    az group create --name "$name" --location "$region" --tags project="$name" lifetime=account --output none
    az storage account create --name "$storage" --resource-group "$name" --location "$region" --sku Standard_LRS \
        --min-tls-version TLS1_2 --allow-blob-public-access false --allow-shared-key-access false \
        --tags project="$name" lifetime=account --output none
    az storage account blob-service-properties update --account-name "$storage" --resource-group "$name" \
        --enable-versioning true --output none
    az role assignment create --role "Storage Blob Data Contributor" --assignee-principal-type User \
        --assignee-object-id "$(az ad signed-in-user show --query id --output tsv)" \
        --scope "$(az storage account show --name "$storage" --resource-group "$name" --query id --output tsv)" \
        --output none

    say "A new right takes a few minutes until every part of Azure knows about it"
    eventually az storage container create --name account --account-name "$storage" --auth-mode login
    eventually az storage container create --name cluster --account-name "$storage" --auth-mode login
}

# Terraform borrows the file with its state while it works. Whoever is stopped in the middle does not give it back. If
# nobody has it now, that is an error to Azure and fine for us.
break_the_lock() {
    az storage blob lease break --blob-name cluster.tfstate --container-name cluster --account-name "$storage" \
        --auth-mode login --output none 2> /dev/null || true
}

# What the pipeline signs in with. None of it is a key, but a public log does not have to show it either.
pipeline_secrets() {
    echo "ARM_SUBSCRIPTION_ID=$ARM_SUBSCRIPTION_ID"
    echo "ARM_TENANT_ID=$(az account show --query tenantId --output tsv)"
    echo "ARM_CLIENT_ID=$(terraform_in account output -raw evening_client_id)"
}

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

# Terraform borrows the file with its state while it works. Whoever is stopped in the middle does not give it back. If
# nobody has it now, that is an error to Azure and fine for us.
break_the_lock() {
    az storage blob lease break --blob-name cluster.tfstate --container-name cluster --account-name "$storage" \
        --auth-mode login --output none 2> /dev/null || true
}

# shellcheck shell=bash
# What is different in AWS. cloud/common.sh sources it, and cloud/azure/cloud.sh has the same names in it.
: "${name:?}" "${region:?}"
export AWS_REGION=$region

account=$(aws sts get-caller-identity --query Account --output text) ||
    fail "AWS does not know who you are. Sign in: aws login --region $region"
bucket=$name-$account
# shellcheck disable=SC2034 # cloud/common.sh uses it.
state_is_in=("-backend-config=bucket=$bucket" "-backend-config=region=$region")

# What the token of kubectl looks like, see cloud/token.sh.
token() { aws eks get-token --cluster-name "$name" --output json; }

registry_login() { aws ecr get-login-password | docker login --username AWS --password-stdin "$1" > /dev/null; }

# A place for the state of Terraform, and the one thing that other projects in this account may need as well.
prepare_account() {
    if ! aws s3api head-bucket --bucket "$bucket" > /dev/null 2>&1; then
        aws s3api create-bucket --bucket "$bucket" \
            --create-bucket-configuration "LocationConstraint=$region" > /dev/null
    fi
    aws s3api put-public-access-block --bucket "$bucket" --public-access-block-configuration \
        BlockPublicAcls=true,IgnorePublicAcls=true,BlockPublicPolicy=true,RestrictPublicBuckets=true
    aws s3api put-bucket-versioning --bucket "$bucket" --versioning-configuration Status=Enabled

    local github=token.actions.githubusercontent.com
    [[ $(aws iam list-open-id-connect-providers --output text) == *"/$github"* ]] ||
        aws iam create-open-id-connect-provider --url "https://$github" --client-id-list sts.amazonaws.com > /dev/null
}

# Terraform puts a file beside its state while it works. Whoever is stopped in the middle leaves it there.
break_the_lock() { aws s3 rm "s3://$bucket/cluster.tfstate.tflock" > /dev/null; }

# What the pipeline signs in with. None of it is a key, but a public log does not have to show it either.
pipeline_secrets() { echo "AWS_ROLE=$(terraform_in account output -raw evening_role)"; }

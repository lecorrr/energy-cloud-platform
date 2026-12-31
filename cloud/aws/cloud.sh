# shellcheck shell=bash
# What is different in AWS. cloud/common.sh sources it, and cloud/azure/cloud.sh has the same names in it.
: "${name:?}" "${region:?}"
export AWS_REGION=$region

account=$(aws sts get-caller-identity --query Account --output text) ||
    fail "AWS does not know who you are. Sign in: aws login"
bucket=$name-$account
# shellcheck disable=SC2034 # cloud/common.sh uses it.
state_is_in=("-backend-config=bucket=$bucket" "-backend-config=region=$region")

# What the token of kubectl looks like, see cloud/token.sh.
token() { aws eks get-token --cluster-name "$name" --output json; }

registry_login() { aws ecr get-login-password | docker login --username AWS --password-stdin "$1" > /dev/null; }

# Terraform puts a file beside its state while it works. Whoever is stopped in the middle leaves it there.
break_the_lock() { aws s3 rm "s3://$bucket/cluster.tfstate.tflock" > /dev/null; }

#!/usr/bin/env bash
# Part of ci/check.sh, in the container with Terraform. Nobody is signed in to a cloud there, and nobody has to be.
set -euo pipefail

# The repository is mounted read-only, and Terraform writes beside its files.
mkdir /tmp/cloud
tar --create --exclude .terraform --directory cloud . | tar --extract --directory /tmp/cloud
cd /tmp/cloud

terraform fmt -check -diff -recursive
for directory in aws/account aws/cluster azure/account azure/cluster; do
    echo "cloud/$directory"
    terraform -chdir="$directory" init -backend=false -input=false -lockfile=readonly > /dev/null
    terraform -chdir="$directory" validate
    terraform -chdir="$directory" test
    tflint --chdir "$directory"
done
trivy config --quiet --skip-check-update --exit-code 1 --severity MEDIUM,HIGH,CRITICAL --ignorefile accepted.yaml .
echo "Both clouds are described without mistakes, and nothing in them is open that should not be"

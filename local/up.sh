#!/usr/bin/env bash
# From nothing to a running platform. Can be run again at any time, and then does only what is missing.
source "$(dirname "$0")/common.sh"

python3 local/preflight.py
scripts/secrets.sh
local/sizes.sh

say "Four nodes, a registry, a Git server and the outside world"
docker compose up --build --detach --quiet-pull --wait --wait-timeout 600
kube_apply < local/outside.yaml
# What everybody in the cluster depends on, name lookups first of all, stays away from the machines that come and go.
for service in coredns metrics-server local-path-provisioner; do
    kube patch deployment "$service" --namespace kube-system \
        --patch '{"spec": {"template": {"spec": {"nodeSelector": {"pool": "system"}}}}}' > /dev/null
done

say "Images, and this repository in the cluster's Git server"
local/deploy.sh

scripts/install.sh 60000

say "Everything runs, and http://argocd.localhost:8624 shows it. The platform itself speaks to apps:"
echo "curl --cacert $state/authority.crt --connect-to ::127.0.0.1:8620 https://api.vohnyk.example/v1/outages/3.1"

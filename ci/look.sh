#!/usr/bin/env bash
# What somebody would want to see first after "make up", "make demo" or "make drill" has failed where nobody can look.
set -uo pipefail

kube() { docker exec energy-cloud-system-1 kubectl "$@" < /dev/null; }

docker ps --all --filter label=com.docker.compose.project=energy-cloud
docker stats --no-stream
kube get nodes
kube get applications --namespace argocd
kube get pods --all-namespaces --output wide
kube get events --all-namespaces --field-selector type=Warning --sort-by .lastTimestamp | tail -40
for what in api notifier; do
    kube logs --namespace energy --selector "app=$what" --prefix --tail 30
done
docker logs --tail 30 energy-cloud-outside-1

#!/usr/bin/env bash
# What somebody would want to see first after an evening has failed where nobody can look. In a cloud the cluster is gone
# a few minutes later, and this is all that is left of it.
source "$(dirname "$0")/../scripts/common.sh"
# Something has failed, so some of these will too.
set +e

show() {
    printf '\n--- %s\n' "$*"
    "$@" 2>&1
}
messages='{range .items[*]}{.metadata.name}{range .status.conditions[?(@.status!="True")]}{"\n    "}{.type}{": "}{.message}{end}{"\n"}{end}'

show kube get nodes --output wide
if [ "$CLUSTER" = local ]; then
    show docker ps --all --filter label=com.docker.compose.project=energy-cloud
    show docker stats --no-stream
else
    show kube get nodepools,nodeclaims --output wide
    show kube get nodeclaims --output jsonpath="$messages"
    show kube get persistentvolumeclaims --all-namespaces
fi
show kube get applications --namespace argocd
show kube get applications --namespace argocd --output \
    jsonpath='{range .items[*]}{.metadata.name}{": "}{.status.operationState.message}{"\n"}{end}'
show kube get pods --all-namespaces --output wide
show kube get gateways,services --namespace envoy-gateway-system
printf '\n--- warnings\n'
kube get events --all-namespaces --field-selector type=Warning --sort-by .lastTimestamp | tail -60
for app in api notifier; do
    show kube logs --namespace energy --selector "app=$app" --prefix --tail 30
done
if [ "$CLUSTER" = local ]; then
    show docker logs --tail 30 energy-cloud-outside-1
else
    show ssh -o "ControlPath=$PWD/$state/way" outside sudo docker logs --tail 30 outside
fi
exit 0

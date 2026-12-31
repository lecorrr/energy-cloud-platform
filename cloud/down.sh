#!/usr/bin/env bash
# Takes away everything that an evening has brought and that costs money, also when only a part of it came up. What stays
# is what cloud/account.sh has made.
source "$(dirname "$0")/common.sh"

if [ -s "$state/kubeconfig" ] && kube get nodes --request-timeout 10s > /dev/null 2>&1; then
    say "First what the cluster has made by itself: the load balancer and the disks"
    # Nobody may repair what is taken away now.
    kube scale statefulset argocd-application-controller --namespace argocd --replicas 0 > /dev/null || true
    kube delete gateway --all --all-namespaces --wait=false > /dev/null || true
    kube delete clusters.postgresql.cnpg.io --all --all-namespaces --wait=false > /dev/null || true
    kube wait --for=delete service --namespace envoy-gateway-system --selector gateway.envoyproxy.io/owning-gateway-name \
        --timeout 180s > /dev/null || true
    kube wait --for=delete persistentvolume --all --timeout 120s > /dev/null || true
fi
if [ -S "$state/way" ]; then ssh -O exit -o "ControlPath=$PWD/$state/way" outside 2> /dev/null || true; fi

say "Then everything that Terraform has made, in ten to fifteen minutes"
# Nothing is made with these two any more, but Terraform wants to have them.
TF_VAR_ssh_key=$(ssh_key)
export TF_VAR_ssh_key TF_VAR_caller=127.0.0.1/32
connect cluster
# Whoever is still working on it was stopped in the middle, or has to stop now.
break_the_lock
destroy() { terraform_in cluster destroy -input=false -auto-approve; }
# What the cluster has made by itself can stand in the way.
destroy || { python3 cloud/leftovers.py --delete && destroy; }

say "Is there anything left?"
python3 cloud/leftovers.py --delete
rm -rf "$state"

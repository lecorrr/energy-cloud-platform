#!/usr/bin/env bash
# From nothing to a running platform. Can be run again at any time, and then does only what is missing.
source "$(dirname "$0")/common.sh"

role_secret() {
    cat << END
---
apiVersion: v1
kind: Secret
metadata: { name: db-$1, namespace: energy }
type: kubernetes.io/basic-auth
stringData: { username: $2, password: $(cat "$state/db-$1") }
END
}

python3 local/preflight.py
local/secrets.sh

say "1/4  Four nodes, a registry, a Git server and the outside world"
docker compose up --build --detach --quiet-pull --wait --wait-timeout 600

say "2/4  Addresses, passwords and keys"
kube_apply < local/outside.yaml
{
    cat << END
apiVersion: v1
kind: Namespace
metadata: { name: energy, labels: { pod-security.kubernetes.io/enforce: restricted } }
---
apiVersion: v1
kind: Secret
metadata: { name: grid-operator, namespace: energy }
stringData: { secret: $(cat "$state/operator-secret") }
---
apiVersion: v1
kind: ConfigMap
metadata: { name: customer-tokens, namespace: energy }
data:
  public.pem: |
$(sed 's/^/    /' "$state/token-public.pem")
END
    role_secret owner energy
    role_secret api api
    role_secret notifier notifier
} | kube_apply

say "3/4  Images, and this repository in the cluster's Git server"
local/deploy.sh

say "4/4  Argo CD, which installs everything else from Git"
# Also when it is there already: an Argo CD that does not start cannot repair itself.
kube create namespace argocd > /dev/null 2>&1 || true
render argocd platform/argocd --namespace argocd --include-crds --values clusters/local/argocd.yaml | kube_apply
render root root --values clusters/local/root.yaml \
    --show-only templates/projects.yaml --show-only templates/root.yaml | kube_apply
local/wait.sh

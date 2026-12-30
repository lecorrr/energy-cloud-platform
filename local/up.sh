#!/usr/bin/env bash
# From nothing to a running platform. Can be run again at any time, and then does only what is missing.
source "$(dirname "$0")/common.sh"

customers=60000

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

say "1/5  Four nodes, a registry, a Git server and the outside world"
docker compose up --build --detach --quiet-pull --wait --wait-timeout 600

say "2/5  Addresses, passwords and keys"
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

# What everybody in the cluster depends on, name lookups first of all, stays away from the machines that come and go.
for service in coredns metrics-server local-path-provisioner; do
    kube patch deployment "$service" --namespace kube-system \
        --patch '{"spec": {"template": {"spec": {"nodeSelector": {"pool": "system"}}}}}' > /dev/null
done

say "3/5  Images, and this repository in the cluster's Git server"
local/deploy.sh

say "4/5  Argo CD, which installs everything else from Git"
# Also when it is there already: an Argo CD that does not start cannot repair itself.
kube create namespace argocd > /dev/null 2>&1 || true
render argocd platform/argocd --namespace argocd --include-crds --values clusters/local/argocd.yaml | kube_apply
render root root --values clusters/local/root.yaml \
    --show-only templates/projects.yaml --show-only templates/root.yaml | kube_apply
local/wait.sh

say "5/5  $customers invented customers"
docker compose exec -T system kubectl exec --stdin --namespace energy service/energy-db-rw --container postgres -- \
    psql --quiet --dbname energy --set ON_ERROR_STOP=1 --set customers="$customers" < local/customers.sql

say "Everything runs. The platform: http://127.0.0.1:8620  Argo CD: http://argocd.localhost:8620"

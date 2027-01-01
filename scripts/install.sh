#!/usr/bin/env bash
# Argo CD for a cluster that has machines and nothing else. It installs the rest from Git. The first argument is how many
# customers there should be. Everything after it goes to Helm, for what is not in Git.
source "$(dirname "$0")/common.sh"

customers=$1
shift

namespace() {
    cat << END
---
apiVersion: v1
kind: Namespace
metadata: { name: $1, labels: { pod-security.kubernetes.io/enforce: $2 } }
END
}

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

say "Passwords and keys"
{
    namespace argocd baseline
    namespace envoy-gateway-system baseline
    namespace energy restricted
    role_secret owner energy
    role_secret api api
    role_secret notifier notifier
    cat << END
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
---
apiVersion: v1
kind: Secret
metadata: { name: public, namespace: envoy-gateway-system }
type: kubernetes.io/tls
stringData:
  tls.crt: |
$(sed 's/^/    /' "$state/public.crt")
  tls.key: |
$(sed 's/^/    /' "$state/public.key")
END
} | kube_apply

say "Argo CD, which installs everything else from Git"
# Also when it is there already: an Argo CD that does not start cannot repair itself.
render argocd platform/argocd --namespace argocd --include-crds --values "clusters/$CLUSTER/argocd.yaml" | kube_apply
# It brings kinds of its own. The cluster takes them at once, and needs a few seconds until it offers them.
projects() {
    render root root --values "clusters/$CLUSTER/root.yaml" "$@" \
        --show-only templates/projects.yaml --show-only templates/root.yaml | kube_apply
}
eventually projects "$@"
scripts/wait.sh

say "$customers invented customers"
scripts/kubectl exec --stdin --namespace energy service/energy-db-rw --container postgres -- \
    psql --quiet --dbname energy --set ON_ERROR_STOP=1 --set customers="$customers" < scripts/customers.sql

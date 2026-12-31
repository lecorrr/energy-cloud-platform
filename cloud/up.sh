#!/usr/bin/env bash
# From an empty network to the running platform, as it is in the last commit. PHONES says how many people there are. From
# the moment Terraform begins this costs money, until cloud/down.sh has run. Can be run again, and then does only what is
# missing.
source "$(dirname "$0")/common.sh"

phones=${PHONES:-60000}
case $phones in
    # The real number, and the real time to tell them.
    640000) deadline=00:20:00 ;;
    # About a tenth of both, so the load in a second is the same.
    60000) deadline=00:02:00 ;;
    *) fail "PHONES can be 60000 or 640000, not $phones" ;;
esac

command -v kubectl > /dev/null || fail "kubectl is not installed"
[ -z "$(git status --porcelain)" ] || fail "Commit your changes first. The cloud gets what is in Git"
commit=$(git rev-parse HEAD)
git fetch --quiet origin "$commit" || fail "GitHub does not have ${commit:0:8} yet, and Argo CD reads it there: git push"

python3 cloud/preflight.py
connect cluster
address() { curl --silent --show-error --fail --ipv4 --max-time 20 https://checkip.amazonaws.com; }
caller=$(address)
[ "$caller" = "$(address)" ] || fail "This computer has several addresses on the internet, and the cluster answers only one"
scripts/secrets.sh

say "Images. If one of them does not build, nothing has cost anything yet"
for image in api notifier schema outside; do
    docker build --quiet --target "$image" --tag "energy-cloud-$image" . > /dev/null
done

say "A network, a cluster and a machine for the outside world, in ten to fifteen minutes"
TF_VAR_ssh_key=$(ssh_key)
export TF_VAR_ssh_key TF_VAR_caller=$caller/32
terraform_in cluster apply -input=false -auto-approve
known() { terraform_in cluster output "$@"; }

cat > "$state/kubeconfig" << END
apiVersion: v1
kind: Config
clusters:
  - name: $name
    cluster: { server: "$(known -raw address)", certificate-authority-data: "$(known -raw authority)" }
users:
  - name: whoever-runs-this
    user:
      exec:
        apiVersion: client.authentication.k8s.io/v1
        command: $PWD/cloud/token.sh
        env: [{ name: CLUSTER, value: $CLUSTER }]
        interactiveMode: Never
contexts:
  - name: $name
    context: { cluster: $name, user: whoever-runs-this }
current-context: $name
END
rm -f "$state/token.json"
eventually kube get nodes

say "Which machines there may be"
# Argo CD takes this over too, but it needs a machine first. A cluster that is a minute old may not know what that is.
machines() {
    render machines platform/machines --values "clusters/$CLUSTER/machines.yaml" --set-json "$(known -json machines)" |
        kube_apply
}
eventually machines

say "Images for the registry"
registry=$(known -raw registry)
registry_login "${registry%%/*}"
tag=$(date --utc +%Y%m%d-%H%M%S)-${commit:0:8}
images=()
for image in api notifier schema; do
    digest=$(publish "$image" "$registry/$image:$tag")
    images+=(--set-string "known.energy.images.$image=$registry/$image@$digest")
done

echo "$commit" > "$state/deployed"
scripts/install.sh "$phones" --set-string "revision=$commit" "${images[@]}" \
    --set-json "known.machines=$(known -json machines)" --set-json "known.energy=$(known -json energy)" \
    --set-string "known.energy.pace.deadline=$deadline"

say "The outside world"
platform=$(kube get gateway public --namespace envoy-gateway-system --output jsonpath='{.status.addresses[0].value}')
cloud/outside.sh "$(known -raw outside)" "$platform"

eventually curl --silent --show-error --fail --max-time 5 --cacert "$state/authority.crt" \
    --connect-to "::$platform:443" https://api.vohnyk.example/v1/outages/3.1

say "Everything runs, and it costs money until: make down CLUSTER=$CLUSTER"

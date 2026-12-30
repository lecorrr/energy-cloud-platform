#!/usr/bin/env bash
# Waits until Argo CD has made the cluster equal to the last deployment.
source "$(dirname "$0")/common.sh"

minutes=15
commit=$(cat "$state/deployed")
applications=$(grep -c 'wave:' deploy/root/values.yaml)
((applications += 1)) # root itself

compare_again() {
    kube annotate application --all --namespace argocd --overwrite argocd.argoproj.io/refresh=normal > /dev/null
}

compare_again
before=""
for ((left = minutes * 20; left > 0; left--)); do
    states=$(kube get applications --namespace argocd --output jsonpath="{range .items[*]}{.metadata.name} {.status.sync.status} {.status.health.status} {.status.sync.revision}{'\n'}{end}")
    waiting=$(awk -v commit="$commit" '!($2 == "Synced" && $3 == "Healthy" && $4 == commit) { print $1 }' <<< "$states")
    if [ -z "$waiting" ] && [ "$(wc -l <<< "$states")" -eq "$applications" ]; then
        echo "     The cluster is equal to ${commit:0:8}"
        exit 0
    fi
    # A young pod may only wait for something that is just being made. From two minutes on its age has an "m" in it.
    broken=$(kube get pods --all-namespaces --no-headers |
        awk '$4 ~ /BackOff|Err|Invalid/ && $NF ~ /[mhd]/ { print $2 ": " $4 }')
    [ "$waiting$broken" = "$before" ] ||
        printf '     Waiting for %s\n' "$(paste -sd ' ' <<< "${waiting:-the applications}")${broken:+, $broken}"
    before=$waiting$broken
    # Argo CD could not compare them, because a part of it was not there yet. By itself it tries again in a minute.
    [[ $states != *" Unknown "* ]] || compare_again
    sleep 3
done

kube get applications --namespace argocd
kube get pods --all-namespaces --field-selector status.phase!=Succeeded | grep -vE '([0-9]+)/\1 +Running' || true
fail "After $minutes minutes the cluster is still not equal to ${commit:0:8}. The tables above say what is missing."

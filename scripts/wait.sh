#!/usr/bin/env bash
# Waits until Argo CD has made the cluster equal to the last deployment.
source "$(dirname "$0")/common.sh"

minutes=20
commit=$(cat "$state/deployed")
applications=$(render root root --values "clusters/$CLUSTER/root.yaml" | grep -c '^kind: Application$')

compare_again() {
    kube annotate application --all --namespace argocd --overwrite argocd.argoproj.io/refresh=normal > /dev/null
}

# Until Argo CD has compared it with what it should be now, it still tells what it knew about the last deployment.
fields="{range .items[*]}{.metadata.name}{'\t'}{.status.sync.status}{'\t'}{.status.health.status}{'\t'}"
fields+="{.status.sync.revision}{'\t'}{.spec.source}{'\t'}{.status.sync.comparedTo.source}{'\t'}"
fields+="{.operation.sync.revision}{'\t'}{.operation.sync.source}{'\n'}{end}"

# Argo CD finishes what it has begun before it looks at anything newer. If a deployment does not work, its repair would
# have to wait until it gives up.
stop_what_is_outdated() {
    local application
    awk -F '\t' -v commit="$commit" '$7 && !($7 == commit && $8 == $5) { print $1 }' <<< "$1" |
        while read -r application; do
            kube patch application "$application" --namespace argocd --type merge \
                --patch '{"status": {"operationState": {"phase": "Terminating"}}}' > /dev/null
        done
}

compare_again
before=""
for ((left = minutes * 20; left > 0; left--)); do
    states=$(kube get applications --namespace argocd --output jsonpath="$fields")
    stop_what_is_outdated "$states"
    waiting=$(awk -F '\t' -v commit="$commit" '!($2 == "Synced" && $3 == "Healthy" && $4 == commit && $5 == $6) { print $1 }' <<< "$states")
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
    [[ $states != *$'\tUnknown\t'* ]] || compare_again
    sleep 3
done

kube get applications --namespace argocd
kube get pods --all-namespaces --field-selector status.phase!=Succeeded | grep -vE '([0-9]+)/\1 +Running' || true
fail "After $minutes minutes the cluster is still not equal to ${commit:0:8}. The tables above say what is missing."

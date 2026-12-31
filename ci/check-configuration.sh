#!/usr/bin/env bash
# Part of ci/check.sh, in the container with the tools.
set -euo pipefail

scripts=(ci/*.sh scripts/*.sh scripts/kubectl local/*.sh local/git/*.sh)
shellcheck "${scripts[@]}"
hadolint Dockerfile ci/tools/Dockerfile local/git/Dockerfile
actionlint
ruff check --quiet
ruff format --quiet --diff
mypy --no-error-summary

# Every application of every cluster, with the files that Argo CD would take.
rendered=$(mktemp -d)
render() {
    local cluster=$1 name=$2 chart=$3
    shift 3
    # A chart that only brings another one along has nothing of ours to look at.
    [ ! -d "$chart/templates" ] || helm lint --quiet --strict "$chart" "$@"
    helm template "$name" "$chart" "$@" > "$rendered/$cluster-$name.yaml"
}
for directory in deploy/clusters/*/; do
    cluster=$(basename "$directory")
    render "$cluster" root deploy/root --values "$directory/root.yaml"
    for chart in deploy/platform/*/; do
        name=$(basename "$chart")
        render "$cluster" "$name" "$chart" --values "$directory/$name.yaml"
    done
    # A deployment writes the digests of the images.
    render "$cluster" energy deploy/energy --values "$directory/energy.yaml" \
        --set images.api=api@sha256:0,images.notifier=notifier@sha256:0,images.schema=schema@sha256:0
done
if grep --line-number --extended-regexp '[0-9]e\+[0-9]' "$rendered"/*-energy.yaml; then
    echo "Helm writes a large number like that. Put it through int in the template." >&2
    exit 1
fi

# The charts of others are in this repository, so they have to be the ones that Chart.yaml names.
for chart in deploy/platform/*/; do
    helm dependency list "$chart" | awk -v chart="$chart" 'NR > 1 && NF && $NF != "ok" { print chart ": " $0; bad = 1 } END { exit bad }'
done

gitleaks git --no-banner --log-level warn --redact --verbose .
echo "Charts, scripts, Dockerfiles and the pipeline are in order, and there is no secret in the history"

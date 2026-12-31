#!/usr/bin/env bash
# Part of ci/check.sh, in the container with the tools.
set -euo pipefail

scripts=(ci/*.sh scripts/*.sh scripts/kubectl local/*.sh local/git/*.sh cloud/*.sh cloud/*/*.sh)
shellcheck "${scripts[@]}"
hadolint Dockerfile ci/tools/Dockerfile ci/terraform/Dockerfile local/git/Dockerfile
actionlint
ruff check --quiet
ruff format --quiet --diff
mypy --no-error-summary

# Every application of every cluster, with the files that Argo CD would take.
rendered=$(mktemp -d)
render() {
    local file=$rendered/$1 name=$2 chart=$3
    shift 3
    # A chart that only brings another one along has nothing of ours to look at.
    [ ! -d "$chart/templates" ] || helm lint --quiet --strict "$chart" "$@"
    helm template "$name" "$chart" "$@" > "$file"
}
for directory in deploy/clusters/*/; do
    cluster=$(basename "$directory")
    render "$cluster-root.yaml" root deploy/root --values "$directory/root.yaml" --set-json 'known.energy={"images": {}}'
    while read -r name chart; do
        values=(--values "$directory/$name.yaml")
        [ ! -f "ci/known/$name.yaml" ] || values+=(--values "ci/known/$name.yaml")
        [ "$name" = root ] || render "$cluster-$name.yaml" "$name" "$chart" "${values[@]}"
    done < <(awk '/^  name: / { name = $2 } /^    path: / { print name, $2 }' "$rendered/$cluster-root.yaml")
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

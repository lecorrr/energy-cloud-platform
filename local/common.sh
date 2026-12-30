# shellcheck shell=bash
# What the scripts here share. Source it, do not run it.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

# The passwords and keys of this computer's cluster. Not in Git, and gone with "make down".
# shellcheck disable=SC2034 # The scripts that source this file use it.
state=.local

say() { printf '\n%s\n' "$*"; }

fail() {
    printf '%s\n' "$*" >&2
    exit 1
}

# Compose wants to know the variables of its file for this too, although it does not need them then.
compose_without_variables() { K3S_TOKEN=- SYSTEM_RESERVED=- APPS_RESERVED=- DATA_RESERVED=- docker compose "$@"; }

# It gets no input, because it would swallow what the loop or the terminal around it still has to say.
kube() { docker compose exec -T system kubectl "$@" < /dev/null; }

kube_apply() { docker compose exec -T system kubectl apply --server-side --force-conflicts --filename - > /dev/null; }

# Files of this repository, rendered by the same Helm that everybody has here.
render() {
    docker run --quiet --rm --volume "$PWD/deploy:/deploy:ro" --workdir /deploy --user "$(id -u):$(id -g)" \
        --env HELM_CACHE_HOME=/tmp/cache --env HELM_CONFIG_HOME=/tmp/config \
        alpine/helm:4.0.5@sha256:68d4c1fbe831786d6a74ad8efee3655a0ab3d03919cb2f4911e3e391e941c0b5 template "$@"
}

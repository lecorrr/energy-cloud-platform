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

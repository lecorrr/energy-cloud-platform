# shellcheck shell=bash
# What the scripts of this computer's own cluster share. Source it, do not run it.
source "$(dirname "${BASH_SOURCE[0]}")/../scripts/common.sh"
[ "$CLUSTER" = local ] || fail "$0 is about the cluster on this computer, and CLUSTER is $CLUSTER"

# Compose wants to know the variables of its file for this too, although it does not need them then.
compose_without_variables() { K3S_TOKEN=- SYSTEM_RESERVED=- APPS_RESERVED=- DATA_RESERVED=- docker compose "$@"; }

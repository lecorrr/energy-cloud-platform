#!/usr/bin/env bash
# Writes .env, from which compose.yaml learns how large its machines are and how they recognize each other.
source "$(dirname "$0")/common.sh"

umask 077
[ -s "$state/k3s-token" ] || openssl rand -hex 24 > "$state/k3s-token"

# A node is a container and sees all of the computer. What does not belong to it is declared as reserved, so that
# Kubernetes counts with the same size that compose.yaml allows.
read -r cpus memory < <(docker info --format '{{.NCPU}} {{.MemTotal}}')
reserved() { echo "cpu=$((cpus * 1000 - $1))m,memory=$((memory / 1048576 - $2))Mi"; }
cat > .env << END
# "make up" writes it, and "make down" deletes it.
K3S_TOKEN=$(cat "$state/k3s-token")
SYSTEM_RESERVED=$(reserved 2000 3584)
APPS_RESERVED=$(reserved 2000 2048)
DATA_RESERVED=$(reserved 2000 2048)
END

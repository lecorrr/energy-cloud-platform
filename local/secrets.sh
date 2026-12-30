#!/usr/bin/env bash
# Makes the passwords and keys of this cluster, once. In version 0.4 Vault takes over.
source "$(dirname "$0")/common.sh"

secret() { [ -s "$state/$1" ] || openssl rand -hex 24 > "$state/$1"; }

mkdir -p "$state"
chmod 700 "$state"
umask 077
for name in k3s-token db-owner db-api db-notifier; do secret "$name"; done
[ -s "$state/operator-secret" ] || printf 'whsec_%s' "$(openssl rand -base64 24)" > "$state/operator-secret"
[ -s "$state/token-key.pem" ] || openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$state/token-key.pem"
openssl pkey -in "$state/token-key.pem" -pubout -out "$state/token-public.pem"
# The outside world reads these two as another user. The directory still keeps everybody else out.
chmod 644 "$state/operator-secret" "$state/token-key.pem"

# A node is a container and sees all of the computer. What does not belong to it is declared as reserved, so that
# Kubernetes counts with the same size that compose.yaml allows.
read -r cpus memory < <(docker info --format '{{.NCPU}} {{.MemTotal}}')
reserved() { echo "cpu=$((cpus * 1000 - $1))m,memory=$((memory / 1048576 - $2))Mi"; }
cat > .env << END
# For compose.yaml. local/secrets.sh writes it, and "make down" deletes it.
K3S_TOKEN=$(cat "$state/k3s-token")
SYSTEM_RESERVED=$(reserved 2000 3584)
APPS_RESERVED=$(reserved 2000 2048)
DATA_RESERVED=$(reserved 2000 2048)
END

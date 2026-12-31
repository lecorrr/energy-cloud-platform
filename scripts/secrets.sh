#!/usr/bin/env bash
# Makes the passwords and keys of a cluster, once. In version 0.4 Vault takes over.
source "$(dirname "$0")/common.sh"

secret() { [ -s "$state/$1" ] || openssl rand -hex 24 > "$state/$1"; }

mkdir -p "$state"
chmod 700 .state "$state"
umask 077
for role in owner api notifier; do secret "db-$role"; done
[ -s "$state/operator-secret" ] || printf 'whsec_%s' "$(openssl rand -base64 24)" > "$state/operator-secret"
[ -s "$state/token-key.pem" ] || openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$state/token-key.pem"
openssl pkey -in "$state/token-key.pem" -pubout -out "$state/token-public.pem"
# The outside world reads these two as another user. The directory still keeps everybody else out.
chmod 644 "$state/operator-secret" "$state/token-key.pem"

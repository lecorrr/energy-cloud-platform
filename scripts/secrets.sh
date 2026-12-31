#!/usr/bin/env bash
# Makes the passwords and keys of a cluster, once. In version 0.4 Vault takes over.
source "$(dirname "$0")/common.sh"

name=api.vohnyk.example

secret() { [ -s "$state/$1" ] || openssl rand -hex 24 > "$state/$1"; }

key() { [ -s "$state/$1" ] || openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$state/$1"; }

mkdir -p "$state"
chmod 700 .state "$state"
umask 077
for role in owner api notifier; do secret "db-$role"; done
[ -s "$state/operator-secret" ] || printf 'whsec_%s' "$(openssl rand -base64 24)" > "$state/operator-secret"
key token-key.pem
openssl pkey -in "$state/token-key.pem" -pubout -out "$state/token-public.pem"

# Nobody signs a certificate for a domain that does not exist. So each cluster has an authority of its own, which signs
# this one and then loses its key.
if [ ! -s "$state/public.crt" ]; then
    key authority.key
    key public.key
    openssl req -x509 -days 365 -subj "/CN=The authority of one cluster" -addext keyUsage=critical,keyCertSign \
        -key "$state/authority.key" -out "$state/authority.crt"
    openssl req -x509 -days 365 -subj "/CN=$name" -addext "subjectAltName=DNS:$name" \
        -addext basicConstraints=critical,CA:FALSE -CA "$state/authority.crt" -CAkey "$state/authority.key" \
        -key "$state/public.key" -out "$state/public.crt"
    rm "$state/authority.key"
fi
# The outside world reads these as another user. The directory still keeps everybody else out.
chmod 644 "$state/operator-secret" "$state/token-key.pem" "$state/authority.crt"

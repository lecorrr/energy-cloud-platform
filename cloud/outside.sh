#!/usr/bin/env bash
# Brings the grid operator, the push service and the phones to their own machine, and opens a way to them from here. The
# arguments are the address of that machine and the one of the platform's load balancer.
source "$(dirname "$0")/common.sh"

machine=ubuntu@$1
platform=$2

# Nobody has seen this machine before, but from the first time on it has to be the same one.
options=(-i "$state/ssh" -o "UserKnownHostsFile=$state/known-hosts" -o StrictHostKeyChecking=accept-new -o LogLevel=ERROR
    -o ConnectTimeout=10 -o ServerAliveInterval=15 -o "ControlPath=$PWD/$state/way")
# shellcheck disable=SC2029 # What is filled in here is meant to be filled in here.
there() { ssh "${options[@]}" "$machine" "$@"; }

eventually there true || fail "The machine of the outside world does not answer at $1"
# That ends with an error after every warning as well. What counts is whether Docker is there.
there cloud-init status --wait < /dev/null > /dev/null 2>&1 || true
there sudo docker version < /dev/null > /dev/null 2>&1 || {
    there tail -n 30 /var/log/cloud-init-output.log < /dev/null >&2 || true
    fail "The machine of the outside world could not install Docker"
}

docker save energy-cloud-outside | gzip --fast | there sudo docker load --quiet > /dev/null
tar --create --directory "$state" authority.crt token-key.pem operator-secret | there tar --extract
# The same container as in compose.yaml.
there "sudo docker rm --force outside
    sudo docker run --detach --name outside --publish 8080:8080 --publish 127.0.0.1:8623:8080 \
        --env Outside__Platform=https://api.vohnyk.example --env Outside__PlatformAddress=$platform \
        --env Outside__TokenIssuer=https://login.vohnyk.example --env Outside__TokenAudience=app \
        --volume \$PWD/authority.crt:/run/secrets/Outside__PlatformAuthority:ro \
        --volume \$PWD/token-key.pem:/run/secrets/Outside__TokenKey:ro \
        --volume \$PWD/operator-secret:/run/secrets/Outside__OperatorSecret:ro \
        energy-cloud-outside" < /dev/null > /dev/null 2>&1 || fail "The outside world does not start on its machine"

# From here on the scripts find it in the same place as in the lab.
if [ -S "$state/way" ]; then there -O exit 2> /dev/null; fi
there -M -f -N -o ExitOnForwardFailure=yes -L 127.0.0.1:8623:127.0.0.1:8623

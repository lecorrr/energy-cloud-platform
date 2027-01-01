# shellcheck shell=bash
# What the scripts share. Source it, do not run it.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

# Every command here is about one cluster: local, aws or azure.
export CLUSTER=${CLUSTER:-local}
# Its passwords and keys. Not in Git, and gone with "make down".
# shellcheck disable=SC2034 # The scripts that source this file use it.
state=.state/$CLUSTER
# The Python scripts of every directory share scripts/lab.py.
export PYTHONPATH=$PWD/scripts

say() { printf '\n%s\n' "$*"; }

fail() {
    printf '%s\n' "$*" >&2
    exit 1
}

# Tries a command for ten minutes. After that one can see why it does not work.
eventually() {
    local left
    for ((left = 120; left > 0; left--)); do
        if "$@" < /dev/null > /dev/null 2>&1; then return; fi
        sleep 5
    done
    "$@" < /dev/null > /dev/null
}

# It gets no input, because it would swallow what the loop or the terminal around it still has to say.
kube() { scripts/kubectl "$@" < /dev/null; }

kube_apply() { scripts/kubectl apply --server-side --force-conflicts --filename - > /dev/null; }

# Builds one of our images, gives it to a registry under this name, and says which digest it has there.
publish() {
    local image=$1 name=$2 digest
    docker build --quiet --target "$image" --tag "$name" . > /dev/null
    docker push --quiet "$name" > /dev/null
    digest=$(docker image inspect --format '{{range .RepoDigests}}{{println .}}{{end}}' "$name" |
        sed -n "s#^${name%:*}@##p" | tail -n 1)
    [ -n "$digest" ] || fail "The registry did not give a digest for $name"
    echo "$digest"
}

# Files of this repository, rendered by the same Helm that everybody has here.
render() {
    docker run --quiet --rm --volume "$PWD/deploy:/deploy:ro" --workdir /deploy --user "$(id -u):$(id -g)" \
        --env HELM_CACHE_HOME=/tmp/cache --env HELM_CONFIG_HOME=/tmp/config \
        alpine/helm:4.0.5@sha256:68d4c1fbe831786d6a74ad8efee3655a0ab3d03919cb2f4911e3e391e941c0b5 template "$@"
}

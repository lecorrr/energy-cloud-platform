# shellcheck shell=bash
# What the scripts of both clouds share. Source it, do not run it.
source "$(dirname "${BASH_SOURCE[0]}")/../scripts/common.sh"
[[ $CLUSTER =~ ^(aws|azure)$ ]] || fail "In which cloud? Say CLUSTER=aws or CLUSTER=azure"

name=energy-cloud
region=$(python3 -c 'import json, sys; print(json.load(sys.stdin)["region"])' < "cloud/$CLUSTER/settings.json")

# Terraform in one of the two directories of this cloud: account or cluster.
terraform_in() {
    local directory=$1
    shift
    terraform -chdir="cloud/$CLUSTER/$directory" "$@"
}

# shellcheck source=cloud/aws/cloud.sh
source "cloud/$CLUSTER/cloud.sh"

# Connects such a directory with its state, which is in the cloud too.
connect() {
    terraform_in "$1" init -input=false -reconfigure "${state_is_in[@]}" > /dev/null ||
        fail "Is this account prepared? make account CLUSTER=$CLUSTER ALARM_EMAIL=you@example.com"
}

# The key to the machine of the outside world. Each evening has its own, which is gone with it.
ssh_key() {
    [ -s "$state/ssh" ] || { mkdir -p "$state" && ssh-keygen -q -t ed25519 -N "" -C "$name" -f "$state/ssh"; }
    cat "$state/ssh.pub"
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

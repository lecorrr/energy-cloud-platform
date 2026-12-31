#!/usr/bin/env bash
# kubectl asks this who it is, see the kubeconfig that cloud/up.sh writes. The cloud's own tool needs a second for an
# answer, and an evening asks hundreds of times. A token is good for at least 14 minutes, so ten of them come from a file.
cd "$(dirname "$0")/.." || exit
saved=.state/$CLUSTER/token.json
if [ -z "$(find "$saved" -mmin -10 2> /dev/null)" ]; then
    source cloud/common.sh
    umask 077
    token > "$saved.new"
    mv "$saved.new" "$saved"
fi
cat "$saved"

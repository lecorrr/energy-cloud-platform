#!/usr/bin/env bash
# Builds the images and gives this working tree, committed or not, to the cluster's Git server. Your own branch, index
# and history stay as they are. An argument is a file with more values for deploy/energy, for an experiment.
source "$(dirname "$0")/common.sh"

registry=127.0.0.1:8621

values="$(cat "${1:-/dev/null}")
images:"
for image in api notifier schema; do
    docker build --quiet --target "$image" --tag "$registry/$image" . > /dev/null
    docker push --quiet "$registry/$image" > /dev/null
    digest=$(docker image inspect --format '{{range .RepoDigests}}{{println .}}{{end}}' "$registry/$image" |
        sed -n "s#^$registry/$image@##p" | tail -n 1)
    [ -n "$digest" ] || fail "The registry did not give a digest for $image"
    values+=$'\n'"  $image: registry:5000/$image@$digest"
done

export GIT_INDEX_FILE=$PWD/$state/index
git read-tree HEAD
git add --all
blob=$(git hash-object -w --stdin <<< "$values")
git update-index --add --cacheinfo "100644,$blob,deploy/clusters/local/deployment.yaml"
# It has no parent. Argo CD's Git looks for what two deployments have in common, and fails if this clone is a shallow one.
commit=$(git -c user.name=local -c user.email=local@localhost \
    commit-tree "$(git write-tree)" -m "Deploy $(git describe --always)")
git push --quiet --force --no-verify http://127.0.0.1:8622/energy-cloud-platform.git "$commit:refs/heads/main"
echo "$commit" > "$state/deployed"

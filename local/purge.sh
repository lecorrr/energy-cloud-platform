#!/usr/bin/env bash
# "make down", and then the images too. Docker refuses for those that another project still needs, and that is right.
source "$(dirname "$0")/common.sh"

local/down.sh
{
    compose_without_variables config --images
    docker image ls --format '{{.Repository}}:{{.Tag}}' \
        --filter 'reference=energy-cloud-*' --filter 'reference=127.0.0.1:8621/*'
    printf '%s\n' alpine/helm:4.0.5 postgres:18.7-alpine
} | sort --unique | while read -r image; do
    ! docker image inspect "$image" > /dev/null 2>&1 || docker image rm "$image" || true
done
echo
echo "What Docker keeps for the next build belongs to your other projects too. To empty it: docker builder prune"

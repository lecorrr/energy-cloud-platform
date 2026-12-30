#!/usr/bin/env bash
# Removes the cluster with everything in it. The images stay, so the next start is faster.
source "$(dirname "$0")/common.sh"

compose_without_variables down --volumes --remove-orphans
rm -rf "$state" .env

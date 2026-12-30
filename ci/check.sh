#!/usr/bin/env bash
# Checks the repository. All it needs is Docker, and it leaves nothing behind in the working tree.
set -euo pipefail
cd "$(dirname "$0")/.."

# Format, warnings as errors, packages with a known weakness, and the tests. Those start a PostgreSQL of their own.
docker build --quiet --target tests --tag energy-cloud-tests . > /dev/null
docker run --rm --network host --volume /var/run/docker.sock:/var/run/docker.sock energy-cloud-tests

#!/usr/bin/env bash
# Checks the repository, or one part of it. GitHub and make both come here, so they check the same. All it needs is
# Docker, and it leaves nothing behind in the working tree.
#
#   ci/check.sh [code|configuration|infrastructure]
set -euo pipefail
cd "$(dirname "$0")/.."

# Format, warnings as errors, packages with a known weakness, and the tests. Those start a PostgreSQL of their own.
check_code() {
    docker build --quiet --target tests --tag energy-cloud-tests . > /dev/null
    docker run --rm --network host --volume /var/run/docker.sock:/var/run/docker.sock energy-cloud-tests
}

# Charts, scripts, Dockerfiles, the pipeline itself, and a search for secrets in the whole history.
check_configuration() {
    docker build --quiet --tag energy-cloud-tools ci/tools > /dev/null
    docker run --rm --user "$(id -u):$(id -g)" --volume "$PWD:/work:ro" energy-cloud-tools ci/check-configuration.sh
}

# Terraform for both clouds, without an account in either of them.
check_infrastructure() {
    docker build --quiet --tag energy-cloud-terraform --file ci/terraform/Dockerfile cloud > /dev/null
    docker run --rm --network none --user "$(id -u):$(id -g)" --volume "$PWD:/work:ro" energy-cloud-terraform \
        ci/check-infrastructure.sh
}

case ${1:-all} in
    all)
        check_code
        check_configuration
        check_infrastructure
        ;;
    code | configuration | infrastructure) "check_$1" ;;
    *)
        echo "Usage: ci/check.sh [code|configuration|infrastructure]" >&2
        exit 2
        ;;
esac

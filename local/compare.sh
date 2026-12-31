#!/usr/bin/env bash
# The same evening without the idea of this project, and then everything back to how it was.
source "$(dirname "$0")/common.sh"

back() {
    say "Back to the usual settings"
    local/deploy.sh
    scripts/wait.sh
}
trap back EXIT

say "Everybody is told at once, and the autoscaler sees nothing but the CPU"
local/deploy.sh local/all-at-once.yaml
scripts/wait.sh
# It says BAD for whoever got no answer, and ends with 3. That is what this is about. Everything else is a mistake here.
python3 scripts/evening.py || [ $? -eq 3 ]

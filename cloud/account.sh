#!/usr/bin/env bash
# Once for each cloud, at a desk and not in the pipeline: a place for the state of Terraform, an alarm about money, and
# the role with which this repository on GitHub, and nothing else, may play an evening. None of it costs anything.
source "$(dirname "$0")/common.sh"

[[ ${ALARM_EMAIL:-} == *@* ]] || fail "Who gets the alarm about money? Say ALARM_EMAIL=you@example.com"
gh auth status > /dev/null 2>&1 || fail "GitHub does not know who you are. Sign in: gh auth login"

say "A place for the state of Terraform"
prepare_account

# GitHub signs with numbers besides the names, because names can be given to somebody else later.
TF_VAR_repository=$(gh api 'repos/{owner}/{repo}' --jq '"\(.owner.login)@\(.owner.id)/\(.name)@\(.id)"')
export TF_VAR_repository TF_VAR_alarm_email=$ALARM_EMAIL
connect account
terraform_in account apply -input=true

say "What the pipeline needs to sign in"
# Only main may use it, so a pull request cannot start anything that costs money.
gh api --method PUT "repos/{owner}/{repo}/environments/$CLUSTER" --input - > /dev/null << END
{ "deployment_branch_policy": { "protected_branches": false, "custom_branch_policies": true } }
END
branches="repos/{owner}/{repo}/environments/$CLUSTER/deployment-branch-policies"
[ "$(gh api "$branches" --jq '[.branch_policies[] | select(.name == "main")] | length')" != 0 ] ||
    gh api --method POST "$branches" --field name=main > /dev/null
pipeline_secrets | gh secret set --env "$CLUSTER" --env-file -
# .github/workflows/night.yml looks into these every night.
clouds=$(gh api 'repos/{owner}/{repo}/environments' --jq '[.environments[].name | select(. == "aws" or . == "azure")] | tojson')
gh variable set CLOUDS --body "$clouds"

say "Ready. An evening at GitHub: gh workflow run evening.yml --field cloud=$CLUSTER"

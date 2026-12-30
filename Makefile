# What can be done with this repository. Everything runs on your own computer and needs Docker with Compose, Bash and
# Python 3. Nothing in here talks to a real cloud.

.DEFAULT_GOAL := help
.PHONY: help check

help: ## Show this
	@awk 'BEGIN { FS = ":.*## " } /^[a-z-]+:.*## / { printf "%-20s %s\n", $$1, $$2 }' $(MAKEFILE_LIST)

check: ## Everything about the code: format, warnings, known weaknesses in packages, tests
	ci/check.sh

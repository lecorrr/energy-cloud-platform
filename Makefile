# What can be done with this repository. Everything runs on your own computer and needs Docker with Compose, Bash and
# Python 3. Nothing in here talks to a real cloud.

.DEFAULT_GOAL := help
.PHONY: help up demo compare drill fences capacity deploy stop down purge \
	check check-code check-configuration check-infrastructure

help: ## Show this
	@awk 'BEGIN { FS = ":.*## " } /^[a-z-]+:.*## / { printf "%-20s %s\n", $$1, $$2 }' $(MAKEFILE_LIST)

up: ## Start the whole platform here: four machines, Argo CD, the services, the grid operator and 60,000 phones
	local/up.sh

demo: ## One evening: the grid operator announces tomorrow's outages and everybody hears about it
	python3 scripts/evening.py

compare: ## The same evening without the idea of this project: everybody is told at once
	local/compare.sh

drill: ## The evening again, while an instance, the sender, the database and a whole machine die
	python3 scripts/drill.py

fences: ## Try from inside who can reach whom, and who runs where
	python3 scripts/fences.py

capacity: ## Measure how many requests one instance of the API answers in a second
	python3 scripts/capacity.py

deploy: ## Build what is here now, committed or not, and roll it out through Git and Argo CD
	local/deploy.sh
	scripts/wait.sh

check: check-code check-configuration check-infrastructure ## Everything that the pipeline checks before it starts a cluster
	@echo "Everything is in order"

check-code: ## The services: format, warnings, known weaknesses in packages, tests against a real PostgreSQL
	ci/check.sh code

check-configuration: ## Charts, scripts, Dockerfiles, the pipeline itself, and a search for secrets
	ci/check.sh configuration

check-infrastructure: ## Terraform: format, validity, tests without an account, known weaknesses
	ci/check.sh infrastructure

stop: ## Stop everything and keep it. "make up" goes on where it was
	docker compose stop

down: ## Stop everything and forget its data. The memory is free again
	local/down.sh

purge: ## The same, and delete the images that were built or downloaded for this. The disk is free again
	local/purge.sh

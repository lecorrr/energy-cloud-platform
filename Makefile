# What can be done with this repository. The lab needs Docker with Compose, Bash and Python 3, and an evening in a cloud
# also Terraform and the cloud's own tool.

# local, aws or azure
CLUSTER ?= local
export CLUSTER
export PYTHONPATH := scripts
place := $(if $(filter local,$(CLUSTER)),local,cloud)

.DEFAULT_GOAL := help
.PHONY: help up demo compare drill fences capacity deploy stop down purge preflight account cost leftovers \
	check check-code check-configuration check-infrastructure

help: ## Show this
	@awk 'BEGIN { FS = ":.*## " } /^## / { print "\n" substr($$0, 4) } \
		/^[a-z-]+:.*## / { printf "  %-22s %s\n", $$1, $$2 }' $(MAKEFILE_LIST)

## Everywhere. In a cloud with CLUSTER=aws or CLUSTER=azure after it

up: ## Start the whole platform: machines, Argo CD, the services, the grid operator and 60,000 phones
	$(place)/up.sh

demo: ## One evening: the grid operator announces tomorrow's outages and everybody hears about it
	python3 scripts/evening.py

drill: ## The evening again, while an instance, the sender, the database and a whole machine die
	python3 scripts/drill.py

fences: ## Try from inside who can reach whom, and who runs where
	python3 scripts/fences.py

capacity: ## Measure how many requests one instance of the API answers in a second
	python3 scripts/capacity.py

down: ## Stop everything and forget its data
	$(place)/down.sh

## Only in the lab, which is on this computer

deploy: ## Build what is here now, committed or not, and roll it out through Git and Argo CD
	local/deploy.sh
	scripts/wait.sh

compare: ## The same evening without the idea of this project: everybody is told at once
	local/compare.sh

stop: ## Stop everything and keep it. "make up" goes on where it was
	docker compose stop

purge: ## Like "down", and delete the images that were built or downloaded for this. The disk is free again
	local/purge.sh

## Only in a cloud, with CLUSTER=aws or CLUSTER=azure after it. "up" costs money from its start until "down" is through

preflight: ## Ask the cloud, for free, whether an evening would work there
	python3 cloud/preflight.py

account: ## Once: a place for the state of Terraform, an alarm about money, and a role for the pipeline. All of it is free
	cloud/account.sh

cost: ## What the evening that is running has cost until now
	python3 cloud/cost.py

leftovers: ## Look for anything that an evening has left over and that costs money
	python3 cloud/leftovers.py

## Without any cluster

check: check-code check-configuration check-infrastructure ## Everything that the pipeline checks before it starts a cluster
	@echo "Everything is in order"

check-code: ## The services: format, warnings, known weaknesses in packages, tests against a real PostgreSQL
	ci/check.sh code

check-configuration: ## Charts, scripts, Dockerfiles, the pipeline itself, and a search for secrets
	ci/check.sh configuration

check-infrastructure: ## Terraform: format, validity, tests without an account, known weaknesses
	ci/check.sh infrastructure

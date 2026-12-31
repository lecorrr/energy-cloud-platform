# Terraform, its checkers and the providers of both clouds, so the check needs neither an account nor the network. The
# build starts in cloud/, because the lock files there say which providers these are.
FROM debian:trixie-slim@sha256:faa19aad47c2bab02ff384beff2e98af8a452d6a089015a639b502e123d48979
COPY --from=hashicorp/terraform:1.17.3@sha256:6d6999dfef9c3b8c2e2b34bd13cd8c5f856b17565933d505c62add4893891a0f /bin/terraform /usr/local/bin/
COPY --from=ghcr.io/terraform-linters/tflint:v0.66.0@sha256:65b9944a9274c4989492c1d79998c2801664bf8a55fddb4bd3a9e6d73a006ddc /usr/local/bin/tflint /usr/local/bin/
COPY --from=ghcr.io/aquasecurity/trivy:0.77.0@sha256:6c905f47039ccead7e05e9c452b9a880e02d5a410d7eb6b70fa71fd9f7f54a36 /usr/local/bin/trivy /usr/local/bin/
RUN apt-get update \
    && apt-get install --yes --no-install-recommends ca-certificates \
    && rm -rf /var/lib/apt/lists/*

ENV CHECKPOINT_DISABLE=1
COPY aws/cluster/versions.tf aws/cluster/.terraform.lock.hcl /aws/
COPY azure/cluster/versions.tf azure/cluster/.terraform.lock.hcl /azure/
RUN mkdir /providers \
    && TF_PLUGIN_CACHE_DIR=/providers terraform -chdir=/aws init -backend=false \
    && TF_PLUGIN_CACHE_DIR=/providers terraform -chdir=/azure init -backend=false \
    && echo 'provider_installation { filesystem_mirror { path = "/providers" } }' > /etc/terraform.rc

ENV TF_CLI_CONFIG_FILE=/etc/terraform.rc HOME=/tmp
WORKDIR /work
USER 65534

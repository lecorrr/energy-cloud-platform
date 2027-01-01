# The tools of the pipeline in one image, so that nobody has to install them and everybody has the same versions.
FROM python:3.15-slim-trixie@sha256:0f67aa500f18586fe4e9bb124c4431661e28e5254fddab76027fc8b8fc751b8a
COPY --from=alpine/helm:4.0.5@sha256:68d4c1fbe831786d6a74ad8efee3655a0ab3d03919cb2f4911e3e391e941c0b5 /usr/bin/helm /usr/local/bin/
COPY --from=koalaman/shellcheck:v0.12.0@sha256:58f379f5dc85dd049c9795f66706745f7cf9c8638f5149f4a5b87c0d42de4149 /bin/shellcheck /usr/local/bin/
COPY --from=hadolint/hadolint:v2.17.0@sha256:fcfb13bca1f605f3eb57d6afe57feb3451d1d4cbdfee1d3bdeeb3e7275b0f569 /bin/hadolint /usr/local/bin/
COPY --from=rhysd/actionlint:1.7.12@sha256:b1934ee5f1c509618f2508e6eb47ee0d3520686341fec936f3b79331f9315667 /usr/local/bin/actionlint /usr/local/bin/
COPY --from=zricethezav/gitleaks:v8.30.1@sha256:c00b6bd0aeb3071cbcb79009cb16a60dd9e0a7c60e2be9ab65d25e6bc8abbb7f /usr/bin/gitleaks /usr/local/bin/
COPY --from=ghcr.io/astral-sh/ruff:0.17.8@sha256:49a800f3cfca89f992186078528dc5b8d331c25256b215b598dabcaa982f98fb /ruff /usr/local/bin/
COPY requirements.txt /
RUN apt-get update \
    && apt-get install --yes --no-install-recommends git \
    && rm -rf /var/lib/apt/lists/* \
    && pip install --no-cache-dir --require-hashes --requirement /requirements.txt

# The repository is mounted read-only, and belongs to whoever runs this.
ENV HOME=/tmp RUFF_NO_CACHE=true MYPY_CACHE_DIR=/tmp/mypy PYTHONDONTWRITEBYTECODE=1
WORKDIR /work
USER 65534

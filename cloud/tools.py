"""The command line tools of the two clouds, with answers that Python understands."""

import json
from pathlib import Path
from typing import Any

import lab

if lab.CLUSTER not in ("aws", "azure"):
    raise lab.Problem("In which cloud? Say CLUSTER=aws or CLUSTER=azure")

NAME = "energy-cloud"
SETTINGS = json.loads(Path(__file__).with_name(lab.CLUSTER).joinpath("settings.json").read_text())
REGION = SETTINGS["region"]
# Amazon hides what EKS has made, unless somebody asks for it.
HIDDEN = "--include-managed-resources"


def aws(*arguments: str, region: str = REGION) -> Any:
    return ask("aws", *arguments, "--output=json", f"--region={region}")


def az(*arguments: str) -> Any:
    return ask("az", *arguments, "--output=json")


def ask(*command: str) -> Any:
    answer = lab.run(*command)
    return json.loads(answer) if answer.strip() else None

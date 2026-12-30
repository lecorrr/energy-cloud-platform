"""What the scripts here share: the cluster and the database."""

import json
import subprocess
from dataclasses import dataclass

SYSTEM_NODE = "energy-cloud-system-1"


class Problem(SystemExit):
    """Ends the script and says why."""


def run(*command: str, text: str | None = None) -> str:
    done = subprocess.run(command, input=text, capture_output=True, text=True, check=False)
    if done.returncode != 0:
        raise Problem(f"{' '.join(command)}\n{done.stderr.strip()}")
    return done.stdout


def kube(*arguments: str) -> str:
    return run("docker", "exec", SYSTEM_NODE, "kubectl", *arguments)


def apply(resource: object) -> None:
    run("docker", "exec", "--interactive", SYSTEM_NODE, "kubectl", "apply", "--filename=-", text=json.dumps(resource))


def refusal(resource: object) -> str:
    """Why the cluster would not take it, or nothing if it would."""
    asked = subprocess.run(
        ("docker", "exec", "--interactive", SYSTEM_NODE, "kubectl", "create", "--dry-run=server", "--filename=-"),
        input=json.dumps(resource),
        capture_output=True,
        text=True,
        check=False,
    )
    return asked.stderr if asked.returncode != 0 else ""


def rows(sql: str) -> list[list[str]]:
    """What the primary database answers."""
    psql = ("psql", "--dbname=energy", "--no-align", "--tuples-only", "--set=ON_ERROR_STOP=1", f"--command={sql}")
    answer = kube("exec", "--namespace=energy", "service/energy-db-rw", "--container=postgres", "--", *psql)
    return [line.split("|") for line in answer.splitlines()]


@dataclass(frozen=True)
class Pod:
    name: str
    address: str
    machine: str


def serving(namespace: str, label: str) -> list[Pod]:
    """The pods that take requests now: neither those that are starting nor those that are on their way out."""
    paths = (
        "metadata.name",
        "status.podIP",
        "spec.nodeName",
        "status.containerStatuses[0].ready",
        "metadata.deletionTimestamp",
    )
    columns = "custom-columns=" + ",".join(f":.{path}" for path in paths)
    lines = kube(
        "get", "pods", f"--namespace={namespace}", f"--selector={label}", "--no-headers", f"--output={columns}"
    ).splitlines()
    return [
        Pod(name, address, machine)
        for name, address, machine, ready, leaves_at in map(str.split, lines)
        if ready == "true" and leaves_at == "<none>"
    ]

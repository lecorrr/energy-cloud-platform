"""What the scripts here share: the outside world, the cluster and the database, and what the customers noticed."""

import contextlib
import json
import os
import re
import subprocess
import urllib.error
import urllib.request
from collections import Counter
from collections.abc import Iterable, Iterator
from dataclasses import dataclass
from pathlib import Path
from typing import Any

CLUSTER = os.environ.get("CLUSTER", "local")
OUTSIDE = "http://127.0.0.1:8623"
KUBECTL = f"{Path(__file__).with_name('kubectl')}"
BUSYBOX = "busybox:1.37.0@sha256:5b0da975d434fb4475a57a353c505122dffbe8b066b7414a3a4391e20bc41028"
PSQL = (
    *("exec", "--stdin", "--pod-running-timeout=2s", "--namespace=energy", "service/energy-db-rw"),
    *("--container=postgres", "--"),
    *("psql", "--dbname=energy", "--quiet", "--no-align", "--tuples-only", "--set=ON_ERROR_STOP=1"),
)


class Problem(SystemExit):
    """Ends the script and says why."""


def ask(method: str, path: str, body: object = None) -> Any:
    """What the simulator of the outside world answers."""
    request = urllib.request.Request(
        OUTSIDE + path,
        method=method,
        data=None if body is None else json.dumps(body).encode(),
        headers={"Content-Type": "application/json"},
    )
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            text = response.read()
    except urllib.error.HTTPError as problem:
        raise Problem(f"{method} {path}: {problem.code} {problem.read().decode()}") from problem
    except OSError as problem:
        raise Problem(f"The outside world does not answer ({problem}). Does 'make up' run through?") from problem
    return json.loads(text) if text else None


def run(*command: str, text: str = "") -> str:
    done = subprocess.run(command, input=text, capture_output=True, text=True, check=False)
    if done.returncode != 0:
        raise Problem(f"{' '.join(command)}\n{done.stderr.strip()}")
    return done.stdout


def kube(*arguments: str, text: str = "") -> str:
    return run(KUBECTL, *arguments, text=text)


def apply(resource: object) -> None:
    kube("apply", "--filename=-", text=json.dumps(resource))


def refusal(resource: object) -> str:
    """Why the cluster would not take it, or nothing if it would."""
    asked = subprocess.run(
        (KUBECTL, "create", "--dry-run=server", "--filename=-"),
        input=json.dumps(resource),
        capture_output=True,
        text=True,
        check=False,
    )
    return asked.stderr if asked.returncode != 0 else ""


def rows(sql: str) -> list[list[str]]:
    """What the primary database answers. If there is none at the moment, that is a problem and not a reason to wait."""
    return [line.split("|") for line in kube(*PSQL, f"--command={sql}").splitlines()]


@contextlib.contextmanager
def locked(table: str) -> Iterator[None]:
    """Whoever wants to use the table waits until this ends, or until this program does."""
    with subprocess.Popen((KUBECTL, *PSQL), stdin=subprocess.PIPE, stdout=subprocess.DEVNULL, text=True) as session:
        print(f"begin; lock table {table};", file=session.stdin, flush=True)
        yield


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


def ready_pods(deployment: str) -> int:
    path = "jsonpath={.status.readyReplicas}"
    return int(kube("get", "deployment", deployment, "--namespace=energy", f"--output={path}") or 0)


@dataclass(frozen=True)
class Report:
    """What the customers noticed. The difference of two reports is what they noticed in between."""

    counts: Counter[str]
    requests_by_ms: Counter[int]
    # From the moment they opened the app, with everything that it had to ask again.
    people_by_ms: Counter[int]

    @classmethod
    def now(cls) -> "Report":
        report = ask("GET", "/report")
        requests, people = (
            Counter({int(ms): count for ms, count in report[name].items()}) for name in ("requestsByMs", "peopleByMs")
        )
        return cls(Counter(report["counts"]), requests, people)

    def __sub__(self, earlier: "Report") -> "Report":
        return Report(
            self.counts - earlier.counts,
            self.requests_by_ms - earlier.requests_by_ms,
            self.people_by_ms - earlier.people_by_ms,
        )

    def refused(self, what: str = "[a-z]+") -> int:
        """Answers that made an app try again: about the outages, the account or a reading, or about all of these."""
        return sum(count for answer, count in self.counts.items() if re.fullmatch(rf"{what} (0|5\d\d)", answer))


def percentile(by_ms: Counter[int], share: float) -> int:
    left = share * by_ms.total()
    for ms, count in sorted(by_ms.items()):
        left -= count
        if left <= 0:
            return ms
    return 0


def table(lines: Iterable[tuple[str, str]]) -> None:
    lines = list(lines)
    width = max(len(name) for name, _ in lines)
    for name, value in lines:
        print(f"  {name:<{width}}  {value}")

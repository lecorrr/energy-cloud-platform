"""Tries out from inside the pods who can reach whom, and looks which machine everybody runs on."""

import json
import sys
import time
import urllib.parse
import uuid
from typing import Any

import lab

# Where to look from: a namespace and a label.
SOURCES = {
    "api": ("energy", "app=api"),
    "notifier": ("energy", "app=notifier"),
    "database": ("energy", "cnpg.io/cluster=energy-db"),
    "gateway": ("envoy-gateway-system", "gateway.envoyproxy.io/owning-gateway-name=public"),
    "autoscaler": ("keda", "app=keda-operator"),
    "argocd": ("argocd", "app.kubernetes.io/name=argocd-server"),
}
OUR_PORTS = {"api": 8080, "notifier": 8080, "database": 5432}
ELSEWHERE = {
    "cluster": "kubernetes.default 443",
    "argocd": "argocd-server.argocd 80",
    "internet": "1.1.1.1 443",
}
TARGETS = (*OUR_PORTS, "push service", *ELSEWHERE)
MAY = {
    "api": {"database"},
    "notifier": {"api", "database", "push service"},
    "database": {"database", "cluster"},
    "gateway": {"api"},
    "autoscaler": {"notifier"},
    "argocd": set[str](),
}
SECONDS_TO_CONNECT = 3


def main() -> None:
    results = [reach(), machines(), intruders()]
    sys.exit(0 if all(results) else 1)


def reach() -> bool:
    """A container without any rights joins a running pod and knocks at every door from there."""
    pods = {source: pods_of(source) for source in SOURCES}
    container = f"fences-{uuid.uuid4().hex[:8]}"
    push_service = where_the_messages_go()
    for source, (namespace, _) in SOURCES.items():
        doors = {**ELSEWHERE, "push service": push_service}
        for target, port in OUR_PORTS.items():
            # A pod always reaches itself, so another one of its kind is the question.
            others = [pod.address for pod in pods[target] if pod.name != pods[source][0].name]
            doors[target] = f"{others[0]} {port}"
        look = {"spec": {"ephemeralContainers": [knocker(container, doors)]}}
        lab.kube(
            "patch",
            "pod",
            pods[source][0].name,
            f"--namespace={namespace}",
            "--subresource=ephemeralcontainers",
            "--type=strategic",
            f"--patch={json.dumps(look)}",
        )

    print(f"  {'can reach':<12}" + "".join(f"{target:>14}" for target in TARGETS))
    fine = True
    for source, (namespace, _) in SOURCES.items():
        pod = f"pod/{pods[source][0].name}"
        wait_until_done(namespace, pod, container)
        reached = set(lab.kube("logs", pod, f"--namespace={namespace}", f"--container={container}").splitlines())
        cells = []
        for target in TARGETS:
            # What the platform's own services do outside of our namespace is not our promise.
            if namespace != "energy" and target not in OUR_PORTS:
                cells.append("")
                continue
            as_promised = (target in reached) == (target in MAY[source])
            fine &= as_promised
            cells.append(("yes" if target in reached else "no") + ("" if as_promised else " (BAD)"))
        print(f"  {source:<12}" + "".join(f"{cell:>14}" for cell in cells))
    return fine


def where_the_messages_go() -> str:
    path = 'jsonpath={.spec.template.spec.containers[0].env[?(@.name=="Push__Url")].value}'
    url = urllib.parse.urlsplit(lab.kube("get", "deployment/notifier", "--namespace=energy", f"--output={path}"))
    return f"{url.hostname} {url.port}"


def pods_of(source: str) -> list[lab.Pod]:
    pods = lab.serving(*SOURCES[source])
    needed = 2 if source in OUR_PORTS else 1
    if len(pods) < needed:
        raise lab.Problem(f"{source}: {len(pods)} of {needed} pods are ready. Try again when everything runs")
    return pods


def knocker(name: str, doors: dict[str, str]) -> object:
    knocks = " & ".join(f"(nc -z -w {SECONDS_TO_CONNECT} {door} && echo '{target}')" for target, door in doors.items())
    return {
        "name": name,
        "image": lab.BUSYBOX,
        "command": ["sh", "-c", f"{knocks} & wait"],
        "securityContext": {
            "allowPrivilegeEscalation": False,
            "capabilities": {"drop": ["ALL"]},
            "runAsNonRoot": True,
            "runAsUser": 65534,
            "seccompProfile": {"type": "RuntimeDefault"},
        },
    }


def wait_until_done(namespace: str, pod: str, container: str) -> None:
    path = f'jsonpath={{.status.ephemeralContainerStatuses[?(@.name=="{container}")].state.terminated.reason}}'
    for _ in range(120):
        if lab.kube("get", pod, f"--namespace={namespace}", f"--output={path}"):
            return
        time.sleep(0.5)
    raise lab.Problem(f"The container {container} in {pod} does not come to an end")


def machines() -> bool:
    """The database alone on its machines, our services on theirs, and what runs the cluster on the third kind."""
    pools = {
        node["metadata"]["name"]: node["metadata"]["labels"]["pool"]
        for node in json.loads(lab.kube("get", "nodes", "--output=json"))["items"]
    }
    running = json.loads(
        lab.kube("get", "pods", "--all-namespaces", "--field-selector=status.phase=Running", "--output=json")
    )["items"]
    pods = [pod for pod in running if not on_every_machine(pod)]
    wrong = [
        f"{pod['metadata']['namespace']}/{pod['metadata']['name']} runs on {pod['spec']['nodeName']}"
        for pod in pods
        if pools[pod["spec"]["nodeName"]] != pool_of(pod)
    ]
    print(f"\n  {len(pods) - len(wrong)} of {len(pods)} pods are on the machines they belong to")
    for line in wrong:
        print(f"  BAD: {line}")
    return not wrong


def on_every_machine(pod: Any) -> bool:
    return any(owner["kind"] == "DaemonSet" for owner in pod["metadata"].get("ownerReferences", []))


def pool_of(pod: Any) -> str:
    labels, namespace = pod["metadata"]["labels"], pod["metadata"]["namespace"]
    if namespace == "energy":
        return "data" if "cnpg.io/cluster" in labels else "apps"
    # Requests from outside arrive at the Envoy of our gateway, and that grows and shrinks with our services.
    return "apps" if labels.get("app.kubernetes.io/name") == "envoy" else "system"


def intruders() -> bool:
    greedy = {
        "apiVersion": "v1",
        "kind": "Pod",
        "metadata": {"name": "greedy", "namespace": "default"},
        "spec": {
            "nodeSelector": {"pool": "data"},
            "containers": [{"name": "greedy", "image": lab.BUSYBOX, "command": ["sleep", "60"]}],
        },
    }
    lab.apply(greedy)
    try:
        time.sleep(3)
        reason = lab.kube(
            "get", "pod/greedy", "--namespace=default", "--output=jsonpath={.status.conditions[0].message}"
        )
    finally:
        lab.kube("delete", "pod/greedy", "--namespace=default", "--grace-period=0", "--force")
    kept_out = "untolerated taint" in reason
    print(f"  A stranger asks for the database's machine: {'refused' if kept_out else 'BAD, it got in'}")

    greedy["metadata"] = {"name": "root", "namespace": "energy"}
    stays_out = "violates PodSecurity" in lab.refusal(greedy)
    print(f"  A pod with root rights in our namespace: {'refused' if stays_out else 'BAD, it got in'}")
    return kept_out and stays_out


if __name__ == "__main__":
    main()

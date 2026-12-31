"""The same evening, while things break: how long do the customers notice it, and is anything lost?"""

import contextlib
import sys
import threading
import time
import traceback
from collections.abc import Callable, Iterator

import evening
import lab

LONGEST_SECONDS = 180
# In a cloud a new one has to be made first.
LONGEST_SECONDS_FOR_A_MACHINE = 600
CALM_SECONDS = 12
# Whoever sends writes down how far it is after each batch of at most 500 phones. If it cannot, the next one tells the
# same phones again rather than leaving them out. Here that can happen three times: the sender dies, the database does,
# and then the machine with the next sender.
MOST_TOLD_TWICE = 3 * 500
# The machines of our services in the lab are containers with fixed addresses, see compose.yaml.
NETWORK = "energy-cloud_default"
CONTAINERS = {"apps-1": ("energy-cloud-apps-1-1", "10.187.20.11"), "apps-2": ("energy-cloud-apps-2-1", "10.187.20.12")}


class Drill(threading.Thread):
    """Breaks one thing after the other, each when the one before is repaired."""

    def __init__(self) -> None:
        super().__init__(daemon=True)
        self.results: list[tuple[str, str]] = []
        self.problem: str | None = None
        self.told_before = told()

    def run(self) -> None:
        try:
            wait("the campaign begins", lambda: told() > self.told_before + 1000, evening.LONGEST_SECONDS_TO_REST + 60)
            self.lose_an_instance()
            self.lose_the_sender()
            self.lose_the_primary_database()
            self.lose_a_machine()
            self.change_the_cluster_by_hand()
        # Whatever it is, the evening goes on, and it is shown at the end.
        except (Exception, SystemExit):  # noqa: BLE001
            self.problem = traceback.format_exc()

    def lose_an_instance(self) -> None:
        before = lab.Report.now()
        kill(lab.serving("energy", "app=api")[0].name)
        time.sleep(5)
        self.note(
            "An instance of the API is killed", f"{(lab.Report.now() - before).refused()} requests had to be sent again"
        )

    def lose_the_sender(self) -> None:
        before = told()
        kill(sender().name)
        # Less than that can still be on its way.
        seconds = wait("somebody is told again", lambda: told() > before + 1000)
        self.note("The notifier that sends is killed", f"another one goes on after {seconds:.0f} s")

    def lose_the_primary_database(self) -> None:
        primary = lab.kube(
            "get", "cluster", "energy-db", "--namespace=energy", "--output=jsonpath={.status.currentPrimary}"
        )
        before = lab.Report.now()
        kill(primary)
        seconds = wait(
            "a reading is confirmed again",
            lambda: lab.Report.now().counts["readingsConfirmed"] > before.counts["readingsConfirmed"] + 10,
        )
        noticed = lab.Report.now() - before
        self.note(
            "The primary database is killed",
            f"readings are confirmed again after {seconds:.0f} s, {noticed.refused()} requests had to be sent again,"
            f" {noticed.refused('outages')} of them about the outages",
        )

    def lose_a_machine(self) -> None:
        """The one that hurts most: with the sender on it, and while the database answers it."""
        the_switch_of = in_the_lab if lab.CLUSTER == "local" else in_a_cloud
        with the_switch_of(sender().machine) as switch_off:
            before = lab.Report.now()
            with the_sender_waiting_for_an_answer():
                switch_off()
            goes_on, last_refusal = wait_until_calm(before)
            again = (lab.Report.now() - before).refused()
            self.note(
                "A machine is switched off",
                f"another notifier goes on after {goes_on:.0f} s, {again} requests had to be sent again,"
                f" the last one after {last_refusal:.0f} s",
            )
        wait(
            "the notifiers are on two machines again",
            lambda: len(machines("notifier")) == 2,
            LONGEST_SECONDS_FOR_A_MACHINE,
        )

    def change_the_cluster_by_hand(self) -> None:
        lab.kube("delete", "networkpolicy", "nobody-by-default", "--namespace=energy")
        seconds = wait(
            "Argo CD puts it back",
            lambda: "nobody-by-default" in lab.kube("get", "networkpolicies", "--namespace=energy", "--output=name"),
        )
        self.note("Somebody deletes a network policy", f"Argo CD puts it back after {seconds:.0f} s")

    def note(self, what: str, result: str) -> None:
        self.results.append((what, result))
        print(f"        {what}: {result}.", flush=True)


@contextlib.contextmanager
def the_sender_waiting_for_an_answer() -> Iterator[None]:
    """
    The database gives it when this ends, and by then nobody is there to take it. To Linux that is not the same as a
    connection on which nobody says anything, see docs/postmortems/08-the-answer-that-nobody-took.md.
    """
    waits = "select 1 from pg_stat_activity where usename = 'notifier' and wait_event_type = 'Lock'"
    with lab.locked("phones"):
        wait("the sender asks for the next phones", lambda: bool(lab.rows(waits)))
        yield


@contextlib.contextmanager
def in_the_lab(machine: str) -> Iterator[Callable[[], None]]:
    container, _ = CONTAINERS[machine]

    def switch_off() -> None:
        # First the cable. A process that is only killed still says goodbye to everybody it had a connection with.
        lab.run("docker", "network", "disconnect", "--force", NETWORK, container)
        lab.run("docker", "kill", container)

    try:
        yield switch_off
    finally:
        switch_on(machine)


@contextlib.contextmanager
def in_a_cloud(machine: str) -> Iterator[Callable[[], None]]:
    """
    Nobody can reach for the switch there. A pod takes the machine's network away instead, first the cards and then all
    the rest, and for everybody else that is the same. It never comes back: Karpenter makes a new machine.
    """
    cut = "for path in /sys/class/net/*/device /sys/class/net/*; do ip link set $(echo $path | cut -d/ -f5) down; done"
    cable = {
        "apiVersion": "v1",
        "kind": "Pod",
        "metadata": {"name": "cable", "namespace": "default"},
        "spec": {
            "nodeName": machine,
            "hostNetwork": True,
            "restartPolicy": "Never",
            "tolerations": [{"operator": "Exists"}],
            "containers": [
                {
                    "name": "cable",
                    "image": lab.BUSYBOX,
                    # The second is for the answer to whoever has said "now".
                    "command": ["sh", "-c", f"until [ -e /now ]; do sleep 0.1; done; sleep 1; {cut}"],
                    "securityContext": {"privileged": True},
                }
            ],
        },
    }

    def switch_off() -> None:
        lab.kube("exec", "cable", "--namespace=default", "--", "touch", "/now")
        time.sleep(2)

    lab.apply(cable)
    try:
        lab.kube("wait", "--for=condition=Ready", "pod/cable", "--namespace=default", "--timeout=120s")
        yield switch_off
    finally:
        lab.kube("delete", "pod/cable", "--namespace=default", "--grace-period=0", "--force", "--wait=false")


def switch_on(machine: str) -> None:
    container, address = CONTAINERS[machine]
    if NETWORK not in lab.run("docker", "inspect", "--format={{json .NetworkSettings.Networks}}", container):
        lab.run(
            "docker",
            "network",
            "connect",
            f"--ip={address}",
            "--alias=platform",
            f"--alias={machine}",
            NETWORK,
            container,
        )
    lab.run("docker", "start", container)


def kill(pod: str) -> None:
    lab.kube("delete", "pod", pod, "--namespace=energy", "--grace-period=0", "--force", "--wait=false")


def told() -> int:
    return lab.Report.now().counts["told"]


def sender() -> lab.Pod:
    """The notifier whose turn it is. When something was lost just before, it takes a moment until one has it again."""
    turn = (
        "select client_addr from pg_locks join pg_stat_activity using (pid)"
        " where locktype = 'advisory' and granted and usename = 'notifier'"
    )
    found: list[lab.Pod] = []

    def one_has_it() -> bool:
        addresses = [address for (address,) in lab.rows(turn)]
        found.extend(pod for pod in lab.serving("energy", "app=notifier") if pod.address in addresses)
        return bool(found)

    wait("a notifier has the turn to send", one_has_it)
    return found[0]


def machines(app: str) -> set[str]:
    return {pod.machine for pod in lab.serving("energy", f"app={app}")}


def wait(what: str, condition: Callable[[], bool], longest_seconds: int = LONGEST_SECONDS) -> float:
    started = time.monotonic()
    while not condition():
        if time.monotonic() - started > longest_seconds:
            raise lab.Problem(f"Waited {longest_seconds} seconds until {what}")
        time.sleep(0.2)
    return time.monotonic() - started


def wait_until_calm(before: lab.Report) -> tuple[float, float]:
    """After how many seconds somebody was told again, and after how many the last request was refused."""
    started = time.monotonic()
    goes_on = last_refusal = seconds = 0.0
    refused = before.refused()
    # An app gives up a request after ten seconds, so what went wrong now can still come to light then.
    while not goes_on or seconds - last_refusal < CALM_SECONDS:
        time.sleep(0.5)
        seconds = time.monotonic() - started
        if seconds > LONGEST_SECONDS:
            raise lab.Problem(f"{LONGEST_SECONDS} seconds later requests are still refused, or nobody is told anything")
        now = lab.Report.now()
        # Less than that can still have been on its way.
        if not goes_on and now.counts["told"] > before.counts["told"] + 1000:
            goes_on = seconds
        if now.refused() > refused:
            refused, last_refusal = now.refused(), seconds
    return goes_on, last_refusal


def main() -> None:
    drill = Drill()
    drill.start()
    try:
        played = evening.play(not_over=drill.is_alive)
        fine = evening.judge(played, MOST_TOLD_TWICE)
        print()
        lab.table(drill.results)
    finally:
        if drill.problem:
            print(f"\nThe drill did not come to its end.\n{drill.problem}", file=sys.stderr)
    sys.exit(0 if fine and not drill.problem else 1)


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        # Whatever was interrupted, both machines run afterwards.
        for name in CONTAINERS if lab.CLUSTER == "local" else ():
            switch_on(name)
        sys.exit(130)

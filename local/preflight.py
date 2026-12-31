"""Finds out now what would otherwise stop the start halfway, and says what to do about it."""

import ipaddress
import json
import re
import shutil
import socket
import subprocess
from pathlib import Path

import lab

PROJECT = "energy-cloud"
MEMORY_MIB = 6000
CPUS = 4
WATCHERS = 512
OLDEST_COMPOSE = (2, 24)
PORTS = (6552, 8620, 8621, 8622, 8623, 8624)
ADDRESSES = ipaddress.ip_network("10.187.20.0/26")


def main() -> None:
    for program in ("docker", "git", "openssl"):
        if not shutil.which(program):
            raise lab.Problem(f"{program} is not installed")
    if subprocess.run(("docker", "info"), capture_output=True, check=False).returncode != 0:
        raise lab.Problem("Docker does not answer. Is it running, and are you in the docker group?")
    version = lab.run("docker", "compose", "version", "--short").strip()
    if tuple(int(number) for number in re.findall(r"\d+", version)[:2]) < OLDEST_COMPOSE:
        raise lab.Problem(
            f"docker compose {version} is too old, {'.'.join(map(str, OLDEST_COMPOSE))} or newer is needed"
        )

    # The rest is about a start. A cluster that runs already has its ports and its memory.
    if not lab.run("docker", "ps", "--quiet", f"--filter=label=com.docker.compose.project={PROJECT}"):
        check_computer()
        check_kernel()
        check_networks()
        check_ports()


def check_computer() -> None:
    cpus = int(lab.run("docker", "info", "--format={{.NCPU}}"))
    if cpus < CPUS:
        raise lab.Problem(f"The cluster needs {CPUS} CPUs, Docker has {cpus}")
    memory = Path("/proc/meminfo").read_text()
    free = int(re.findall(r"MemAvailable: +(\d+)", memory)[0]) // 1024
    if free < MEMORY_MIB:
        running = lab.run("docker", "ps", "--format={{.Names}}").split()
        raise lab.Problem(
            f"The cluster needs {MEMORY_MIB} MiB of memory and {free} are free.\n"
            f"These containers run now: {' '.join(running) or 'none'}"
        )


def check_kernel() -> None:
    settings = []
    if int(Path("/proc/sys/fs/inotify/max_user_instances").read_text()) < WATCHERS:
        settings.append("sudo sysctl fs.inotify.max_user_instances=1024")
    # Without it two pods on the same machine do not reach each other through a service. Docker loads it only when it
    # needs it for itself.
    if not Path("/proc/sys/net/bridge").exists():
        settings.append("sudo modprobe br_netfilter")
    if settings:
        raise lab.Problem(
            "Four Kubernetes nodes need more from this computer than it gives by itself. Until the next restart:\n"
            + "\n".join(f"  {setting}" for setting in settings)
        )


def check_networks() -> None:
    """The machines have fixed addresses, so Docker cannot simply take others when these are in use."""
    for network in json.loads(
        lab.run("docker", "network", "inspect", *lab.run("docker", "network", "ls", "--quiet").split())
    ):
        for config in network["IPAM"]["Config"] or []:
            theirs = ipaddress.ip_network(config["Subnet"])
            if network["Name"] != f"{PROJECT}_default" and theirs.version == 4 and theirs.overlaps(ADDRESSES):
                raise lab.Problem(
                    f"The Docker network {network['Name']} has the addresses {theirs}. The cluster needs {ADDRESSES}.\n"
                    f"If nothing uses it any more: docker network rm {network['Name']}"
                )


def check_ports() -> None:
    for port in PORTS:
        with socket.socket() as probe:
            probe.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            try:
                probe.bind(("127.0.0.1", port))
            except OSError as problem:
                raise lab.Problem(f"Port {port} on this computer is taken: {problem.strerror}") from problem


if __name__ == "__main__":
    main()

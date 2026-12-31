"""Looks for what an evening has left over and still costs money. With --delete it goes on until nothing is there."""

import subprocess
import sys
import time
from collections.abc import Iterator
from dataclasses import dataclass

import lab
from tools import HIDDEN, NAME, REGION, aws, az

LONGEST_SECONDS = 1500
SECONDS_BETWEEN = 20

# What comes with an evening has the first tag, and what the cluster itself makes in AWS also the second.
TAGS = {"lifetime": "evening", "eks:eks-cluster-name": NAME}
EC2 = (
    (
        *("machine", "InstanceId", ("describe-instances", HIDDEN)),
        *("Reservations[].Instances[?State.Name!='terminated'][]", ("terminate-instances", "--instance-ids")),
    ),
    (
        *("NAT gateway", "NatGatewayId", ("describe-nat-gateways",)),
        *("NatGateways[?State!='deleted']", ("delete-nat-gateway", "--nat-gateway-id")),
    ),
    ("address", "AllocationId", ("describe-addresses",), "Addresses[]", ("release-address", "--allocation-id")),
    ("disk", "VolumeId", ("describe-volumes", HIDDEN), "Volumes[]", ("delete-volume", "--volume-id")),
    # It costs nothing, but the next evening wants to make one with the same name.
    ("key", "KeyName", ("describe-key-pairs",), "KeyPairs[]", ("delete-key-pair", "--key-name")),
)


@dataclass(frozen=True)
class Leftover:
    what: str
    name: str
    delete: tuple[str, ...]


def main() -> None:
    find = {"aws": in_aws, "azure": in_azure}[lab.CLUSTER]
    started = time.monotonic()
    refusals = ""
    while left := list(find()):
        for thing in left:
            print(f"  Still there: {thing.what} {thing.name}", flush=True)
        if "--delete" not in sys.argv:
            raise lab.Problem(f"This goes on costing money: make down CLUSTER={lab.CLUSTER}")
        if time.monotonic() - started > LONGEST_SECONDS:
            raise lab.Problem(f"After {LONGEST_SECONDS // 60} minutes it is still there. Delete it by hand\n{refusals}")
        # Some of them need each other, so not all of this works at once. What is still there gets its turn again.
        tries = [subprocess.run(thing.delete, capture_output=True, text=True, check=False) for thing in left]
        refusals = "".join(done.stderr for done in tries)
        time.sleep(SECONDS_BETWEEN)
    print("  Nothing is left over")


def in_aws() -> Iterator[Leftover]:
    def leftover(what: str, name: str, *delete: str) -> Leftover:
        return Leftover(what, name, ("aws", *delete, f"--region={REGION}"))

    if NAME in aws("eks", "list-clusters")["clusters"]:
        yield leftover("cluster", NAME, "eks", "delete-cluster", f"--name={NAME}")
    for repository in aws("ecr", "describe-repositories")["repositories"]:
        name = repository["repositoryName"]
        if name.startswith(f"{NAME}/"):
            yield leftover("registry", name, "ecr", "delete-repository", "--force", f"--repository-name={name}")

    for balancer in aws("elbv2", "describe-load-balancers")["LoadBalancers"]:
        arn = balancer["LoadBalancerArn"]
        if from_an_evening(aws("elbv2", "describe-tags", f"--resource-arns={arn}")["TagDescriptions"][0]["Tags"]):
            yield leftover("load balancer", arn, "elbv2", "delete-load-balancer", f"--load-balancer-arn={arn}")

    for what, name, question, answer, delete in EC2:
        for thing in aws("ec2", *question, f"--query={answer}.{{name: {name}, tags: Tags}}"):
            if from_an_evening(thing["tags"]):
                yield leftover(what, thing["name"], "ec2", *delete, thing["name"])


def from_an_evening(tags: list[dict[str, str]] | None) -> bool:
    return any(TAGS.get(tag["Key"]) == tag["Value"] for tag in tags or [])


def in_azure() -> Iterator[Leftover]:
    for resource in az("resource", "list", f"--resource-group={NAME}-evening"):
        yield Leftover(resource["type"], resource["name"], ("az", "resource", "delete", f"--ids={resource['id']}"))
    machines = f"{NAME}-machines"
    if az("group", "exists", f"--name={machines}"):
        yield Leftover("group", machines, ("az", "group", "delete", "--yes", "--no-wait", f"--name={machines}"))


if __name__ == "__main__":
    main()

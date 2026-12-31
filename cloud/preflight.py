"""Asks the cloud, for free, whether an evening would work there, and says what to do if it would not."""

import os
import re
import shutil
import subprocess
from typing import Any

import lab
from tools import NAME, REGION, SETTINGS, aws, az

# The most that run at the same time: 2 for the system, 4 for our services, 6 for the database, 2 for the outside world,
# and 2 for a new machine while an old one is still there.
PROCESSORS = 16
UBUNTU = "/aws/service/canonical/ubuntu/server/24.04/stable/current/amd64/hvm/ebs-gp3/ami-id"

# What has to be installed, how it says its version, and the oldest one that knows all that is asked here.
TERRAFORM = ("terraform", ("version", "-json"), r'"terraform_version": "([\d.]+)', (1, 15))
KUBECTL = ("kubectl", ("version", "--client"), r"Client Version: v([\d.]+)", (1, 36))
AWS = ("aws", ("--version",), r"aws-cli/([\d.]+)", (2, 35))
AZURE = ("az", ("version",), r'"azure-cli": "([\d.]+)', (2, 80))


class Findings:
    def __init__(self) -> None:
        self.problems: list[str] = []

    def note(self, what: str, value: str, problem: str = "") -> None:
        print(f"  {'BAD' if problem else 'ok '} {what:<20}{value}", flush=True)
        if problem:
            self.problems.append(problem)

    def note_zones(self, *with_a_machine: set[str]) -> None:
        zones = set[str]().union(*with_a_machine)
        problem = "The database needs machines in three zones. Try others in settings.json" if len(zones) < 3 else ""
        self.note("Zones", f"{len(zones)} with one of these machines, 3 needed", problem)

    def note_processors(self, allowed: int, in_use: int, how_to_ask: str) -> None:
        self.note(
            "Processors",
            f"{allowed} allowed, {in_use} in use, {PROCESSORS} needed",
            f"Not enough processors. A higher limit costs nothing: {how_to_ask}"
            if allowed - in_use < PROCESSORS
            else "",
        )


def main() -> None:
    found = Findings()
    # The pipeline brings its own, and whoever only starts that does not need one.
    if shutil.which("kubectl"):
        check_tools(found, KUBECTL)
    {"aws": in_aws, "azure": in_azure}[lab.CLUSTER](found)
    if found.problems:
        raise lab.Problem("\n" + "\n".join(found.problems))


def check_tools(found: Findings, *tools: tuple[str, tuple[str, ...], str, tuple[int, ...]]) -> None:
    for name, question, pattern, oldest in tools:
        if not shutil.which(name):
            raise lab.Problem(f"{name} is not installed")
        said = re.search(pattern, lab.run(name, *question))
        version = said[1] if said else "unknown"
        new_enough = said and tuple(int(number) for number in version.split(".")) >= oldest
        needed = ".".join(str(number) for number in oldest)
        found.note(name, version, "" if new_enough else f"{name} has to be {needed} or newer")


def in_aws(found: Findings) -> None:
    check_tools(found, TERRAFORM, AWS)
    who = aws("sts", "get-caller-identity")["Arn"].rsplit(":", 1)[1]
    found.note("Signed in", who, "Sign in as a user, not as the owner of the account" if who == "root" else "")
    on_free_plan = check_aws_plan(found)

    wanted = SETTINGS["kubernetes"]
    offered = aws("eks", "describe-cluster-versions", f"--cluster-versions={wanted}")["clusterVersions"]
    support = offered[0]["versionStatus"] if offered else "NOT_OFFERED"
    problem = f"Kubernetes {wanted} costs six times as much now. Raise it in cloud/aws/settings.json"
    found.note(f"Kubernetes {wanted}", support.lower(), problem if support != "STANDARD_SUPPORT" else "")

    image = aws("ssm", "get-parameter", f"--name={UBUNTU}")["Parameter"]["Value"]
    found.note_zones(*[aws_machine(found, kind, image, on_free_plan) for kind in SETTINGS["machine_types"]])

    if NAME in aws("eks", "list-clusters")["clusters"]:
        found.note("Now", "an evening is running, so the room for it is not free")
        return
    running = "--filters=Name=instance-state-name,Values=running"
    machines = aws("ec2", "describe-instances", running, "--query=Reservations[].Instances[].CpuOptions")
    quota = "--service-code ec2 --quota-code L-1216C47A"
    found.note_processors(
        int(aws("service-quotas", "get-service-quota", *quota.split())["Quota"]["Value"]),
        sum(cpu["CoreCount"] * cpu["ThreadsPerCore"] for cpu in machines),
        f"aws service-quotas request-service-quota-increase {quota} --desired-value 32",
    )
    for what, count in (
        ("Networks", len(aws("ec2", "describe-vpcs")["Vpcs"])),
        ("Fixed addresses", len(aws("ec2", "describe-addresses")["Addresses"])),
    ):
        found.note(what, f"{count} of 5", f"{what}: all are in use, and the evening needs one" if count >= 5 else "")


def check_aws_plan(found: Findings) -> bool:
    """Whether the account is on the plan that never charges anything, but does not have every machine either."""
    try:
        plan = aws("freetier", "get-account-plan-state", region="us-east-1")
    except lab.Problem:
        # Accounts from before July 2025 have none.
        found.note("Plan", "none, everything is paid for")
        return False
    credit = plan.get("accountPlanRemainingCredits", {}).get("amount", 0)
    until = plan.get("accountPlanExpirationDate", "")[:10]
    # Everybody can read what the pipeline says, and this is nobody's business.
    left = "" if "GITHUB_ACTIONS" in os.environ else f", {credit:.2f} USD of credit left, until {until}"
    found.note("Plan", plan["accountPlanType"].lower() + left)
    return bool(plan["accountPlanType"] == "FREE")


def aws_machine(found: Findings, kind: str, image: str, on_free_plan: bool) -> set[str]:
    """Whether Amazon would start one, and in which zones."""
    described = aws("ec2", "describe-instance-types", f"--instance-types={kind}")["InstanceTypes"][0]
    zones = aws(
        *("ec2", "describe-instance-type-offerings", "--location-type=availability-zone"),
        f"--filters=Name=instance-type,Values={kind}",
    )["InstanceTypeOfferings"]
    # Amazon goes through all of it as if it were real, and refuses only at the very end.
    order = ("run-instances", "--dry-run", f"--instance-type={kind}", f"--image-id={image}", f"--region={REGION}")
    refusal = subprocess.run(("aws", "ec2", *order), capture_output=True, text=True, check=False).stderr.strip()
    problem = ""
    if on_free_plan and not described["FreeTierEligible"]:
        problem = f"The free plan does not have {kind}"
    elif "DryRunOperation" not in refusal:
        problem = f"Amazon would not start a {kind}: {refusal}"
    elif kind == SETTINGS["machine_types"][0] and len(zones) < 3:
        # Karpenter looks for a zone that has one. But Terraform asks for the first of them in the first zone.
        problem = f"Not every zone has {kind}. Put another one first in cloud/aws/settings.json"
    found.note(kind, f"in {len(zones)} zones", problem)
    return {zone["Location"] for zone in zones}


def in_azure(found: Findings) -> None:
    check_tools(found, TERRAFORM, AZURE)
    account = az("account", "show")
    subscription = az("rest", "--method=get", f"--url=/subscriptions/{account['id']}?api-version=2022-12-01")
    policies = subscription["subscriptionPolicies"]
    found.note("Subscription", f"{account['name']}, {policies['quotaId']}, spending limit {policies['spendingLimit']}")

    wanted = SETTINGS["kubernetes"]
    offered = sorted(version["version"] for version in az("aks", "get-versions", f"--location={REGION}")["values"])
    problem = f"{REGION} has Kubernetes {', '.join(offered)}. Change it in cloud/azure/settings.json"
    found.note(f"Kubernetes {wanted}", f"in {REGION}", problem if wanted not in offered else "")

    # The two lists do not agree on what is a capital letter.
    limits = {limit["name"]["value"].lower(): limit for limit in az("vm", "list-usage", f"--location={REGION}")}
    question = ("vm", "list-skus", "--resource-type=virtualMachines", "--size=Standard_D2", "--all")
    sizes = {size["name"]: size for size in az(*question, f"--location={REGION}")}
    found.note_zones(*[azure_machine(found, kind, sizes.get(kind), limits) for kind in SETTINGS["machine_types"]])

    if az("group", "exists", f"--name={NAME}-machines"):
        found.note("Now", "an evening is running, so the room for it is not free")
        return
    ask = f"portal.azure.com, Quotas, Compute, {REGION}, Total Regional vCPUs and the family of the machines"
    if policies["quotaId"].startswith("FreeTrial"):
        ask += ". Before that upgrade the free trial to pay as you go. The credit stays, but the spending limit goes"
    found.note_processors(int(limits["cores"]["limit"]), int(limits["cores"]["currentValue"]), ask)


def azure_machine(found: Findings, kind: str, size: Any, limits: dict[str, Any]) -> set[str]:
    """Whether this subscription gets one, and in which zones."""
    if not size or any(restriction["type"] == "Location" for restriction in size["restrictions"]):
        # Karpenter takes another one then. But Terraform asks for the first by name.
        problem = f"Microsoft gives this subscription no {kind}. Put another one first in cloud/azure/settings.json"
        found.note(kind, "not for this subscription", problem if kind == SETTINGS["machine_types"][0] else "")
        return set()
    closed = {zone for one in size["restrictions"] for zone in one["restrictionInfo"]["zones"] or []}
    zones = set[str](size["locationInfo"][0]["zones"] or []) - closed
    allowed = limits.get(size["family"].lower(), {}).get("limit", "an unknown number of")
    found.note(kind, f"in {len(zones)} zones, {allowed} processors of its family")
    return zones


if __name__ == "__main__":
    main()

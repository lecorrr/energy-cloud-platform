"""What the evening that is running has cost until now, at list prices. The bill comes a day later, and is right."""

import datetime
import json
import re
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from collections.abc import Iterator
from dataclasses import dataclass
from typing import Any

import lab
from tools import HIDDEN, NAME, REGION, aws, az

HOURS_IN_A_MONTH = 730
NOW = datetime.datetime.now(datetime.UTC)
# Amazon's short names for its regions, which only the bill uses.
BILLED_AS = {"eu-central-1": "EUC1", "eu-north-1": "EUN1"}
OF_AN_EVENING = "--filters=Name=tag:lifetime,Values=evening"
# Azure sells disks in these sizes. One that is smaller costs as much as the next of them.
GIGABYTES = {1: 4, 2: 8, 3: 16, 4: 32, 6: 64, 10: 128}
SOLD_AS = {"StandardSSD_LRS": ("Standard SSD", "E"), "Premium_LRS": ("Premium SSD", "P")}
AZURE_MACHINE = "{size: hardwareProfile.vmSize, created: timeCreated}"
# The tool has written the size in both ways.
AZURE_DISK = "{sku: sku.name, gigabytes: diskSizeGB || diskSizeGb, created: timeCreated}"
LONGEST_SECONDS_FOR_A_PRICE = 150

# From when until when something was there. Without an end it still is.
Life = tuple[str, str | None]


@dataclass(frozen=True)
class Line:
    what: str
    amount: float
    unit: str
    usd: float
    # What it costs if it goes on for an hour. Traffic does not.
    usd_per_hour: float = 0


def main() -> None:
    lines = [line for line in {"aws": in_aws, "azure": in_azure}[lab.CLUSTER]() if line.amount]
    for line in lines:
        print(f"  {line.what:<44}{line.amount:8.2f} {line.unit:<4} ${line.usd:6.2f}")
    print(f"  {'Until now':<58}${sum(line.usd for line in lines):6.2f}")
    print(f"  {'Another hour like this':<58}${sum(line.usd_per_hour for line in lines):6.2f}")
    print("\n  Without credits and free hours. Not in it: traffic to the internet, and what Azure has deleted already.")


def by_the_hour(what: str, lives: list[Life], price: float) -> Line:
    seconds = sum((moment(end) - moment(begin)).total_seconds() for begin, end in lives)
    still_there = sum(end is None for _, end in lives)
    return Line(f"{len(lives)} x {what}", seconds / 3600, "h", seconds / 3600 * price, still_there * price)


def moment(text: str | None) -> datetime.datetime:
    return datetime.datetime.fromisoformat(text).astimezone(datetime.UTC) if text else NOW


def in_aws() -> Iterator[Line]:
    cluster = aws("eks", "describe-cluster", f"--name={NAME}")["cluster"]
    price = aws_price("AmazonEKS", "AmazonEKS-Hours:perCluster", "CreateOperation")
    yield by_the_hour("Kubernetes", [(cluster["createdAt"], None)], price)
    yield from aws_machines()
    yield from aws_network(cluster["resourcesVpcConfig"]["vpcId"], cluster["createdAt"])


def aws_machines() -> Iterator[Line]:
    reservations = aws("ec2", "describe-instances", HIDDEN, OF_AN_EVENING)["Reservations"]
    machines = [machine for reservation in reservations for machine in reservation["Instances"]]
    for kind in sorted({machine["InstanceType"] for machine in machines}):
        alike = [machine for machine in machines if machine["InstanceType"] == kind]
        price = aws_price("AmazonEC2", f"BoxUsage:{kind}", "RunInstances")
        yield by_the_hour(kind, [aws_life(machine) for machine in alike], price)
        run_by_amazon = [aws_life(machine) for machine in alike if machine.get("Operator", {}).get("Managed")]
        price = aws_price("AmazonEKS", f"EKS-Auto:{kind}-management-hours", "EKSAutoUsage")
        yield by_the_hour(f"{kind}, run by Amazon", run_by_amazon, price)

    volumes = aws("ec2", "describe-volumes", HIDDEN, OF_AN_EVENING)["Volumes"]
    price = aws_price("AmazonEC2", "EBS:VolumeUsage.gp3") / HOURS_IN_A_MONTH
    for size in sorted({volume["Size"] for volume in volumes}):
        lives: list[Life] = [(volume["CreateTime"], None) for volume in volumes if volume["Size"] == size]
        yield by_the_hour(f"disk of {size} GB", lives, price * size)


def aws_life(machine: Any) -> Life:
    # Amazon says the time only in a sentence: User initiated (2026-12-31 18:02:11 GMT)
    ended = re.search(r"\((.+) GMT\)", machine.get("StateTransitionReason", ""))
    return machine["LaunchTime"], f"{ended[1]}+00:00" if ended else None


def aws_network(network: str, began: str) -> Iterator[Line]:
    balancers = aws("elbv2", "describe-load-balancers")["LoadBalancers"]
    lives: list[Life] = [(one["CreatedTime"], None) for one in balancers if one["VpcId"] == network]
    yield by_the_hour("load balancer", lives, aws_price("AWSELB", "LoadBalancerUsage", "LoadBalancing:Network"))

    here = f"Name=vpc-id,Values={network}"
    cards = aws("ec2", "describe-network-interfaces", HIDDEN, f"--filters={here}")["NetworkInterfaces"]
    lives = [(began, None) for card in cards if card.get("Association", {}).get("PublicIp")]
    yield by_the_hour("public address", lives, aws_price("AmazonVPC", "PublicIPv4:InUseAddress"))

    for gateway in aws("ec2", "describe-nat-gateways", f"--filter={here}")["NatGateways"]:
        price = aws_price("AmazonEC2", "NatGateway-Hours", "NatGateway")
        yield by_the_hour("NAT gateway", [(gateway["CreateTime"], None)], price)
        gigabytes = aws_traffic(gateway) / 1e9
        price = aws_price("AmazonEC2", "NatGateway-Bytes", "NatGateway")
        yield Line("Traffic through it, above all images", gigabytes, "GB", gigabytes * price)


def aws_traffic(gateway: Any) -> float:
    return sum(
        float(point["Sum"])
        for metric in ("BytesInFromSource", "BytesInFromDestination")
        for point in aws(
            *("cloudwatch", "get-metric-statistics", "--namespace=AWS/NATGateway", f"--metric-name={metric}"),
            *(f"--dimensions=Name=NatGatewayId,Value={gateway['NatGatewayId']}", "--statistics=Sum", "--period=3600"),
            *(f"--start-time={gateway['CreateTime']}", f"--end-time={NOW.isoformat()}"),
        )["Datapoints"]
    )


def aws_price(service: str, usage: str, operation: str = "") -> float:
    filters = [f"Type=TERM_MATCH,Field=usagetype,Value={BILLED_AS[REGION]}-{usage}"]
    if operation:
        filters.append(f"Type=TERM_MATCH,Field=operation,Value={operation}")
    question = ("pricing", "get-products", f"--service-code={service}", "--filters", *filters)
    offers = [json.loads(offer) for offer in aws(*question, region="us-east-1")["PriceList"]]
    terms = [term for offer in offers for term in offer["terms"]["OnDemand"].values()]
    steps = [step for term in terms for step in term["priceDimensions"].values()]
    return the_only({float(step["pricePerUnit"]["USD"]) for step in steps}, usage)


def in_azure() -> Iterator[Line]:
    groups = [f"--resource-group={NAME}-{name}" for name in ("evening", "machines")]
    things = [thing for group in groups for thing in az("resource", "list", group)]
    machines = [
        *(machine for group in groups for machine in az("vm", "list", group, f"--query=[].{AZURE_MACHINE}")),
        # The machine of the system belongs to a set, which is not in the same list.
        *(
            {"size": thing["sku"]["name"], "created": thing["createdTime"]}
            for thing in things
            if thing["type"] == "Microsoft.Compute/virtualMachineScaleSets"
        ),
    ]
    for size in sorted({machine["size"] for machine in machines}):
        lives: list[Life] = [(machine["created"], None) for machine in machines if machine["size"] == size]
        price = azure_price(f"armSkuName eq '{size}'", size.removeprefix("Standard_").replace("_", " "))
        yield by_the_hour(size, lives, price)

    disks = [disk for group in groups for disk in az("disk", "list", group, f"--query=[].{AZURE_DISK}")]
    for sku, size in sorted({(disk["sku"], disk["gigabytes"]) for disk in disks}):
        lives = [(disk["created"], None) for disk in disks if (disk["sku"], disk["gigabytes"]) == (sku, size)]
        product, letter = SOLD_AS[sku]
        number = next(number for number, gigabytes in GIGABYTES.items() if size <= gigabytes)
        price = azure_price(f"productName eq '{product} Managed Disks'", f"{letter}{number} LRS Disk")
        yield by_the_hour(f"disk of {size} GB, {product}", lives, price / HOURS_IN_A_MONTH)

    lives = [(one["createdTime"], None) for one in things if one["type"] == "Microsoft.Network/publicIPAddresses"]
    price = azure_price("serviceName eq 'Virtual Network'", "Standard IPv4 Static Public IP")
    yield by_the_hour("public address", lives, price)
    lives = [(one["createdTime"], None) for one in things if one["type"] == "Microsoft.Network/loadBalancers"]
    rules = "Standard Included LB Rules and Outbound Rules"
    yield by_the_hour("load balancer", lives, azure_price("serviceName eq 'Load Balancer'", rules, region="Global"))
    yield Line("Registry", 1, "day", azure_price("serviceName eq 'Container Registry'", "Basic Registry Unit"))


def azure_price(what: str, meter: str, region: str = REGION) -> float:
    query = f"{what} and armRegionName eq '{region}' and meterName eq '{meter}' and priceType eq 'Consumption'"
    address = "https://prices.azure.com/api/retail/prices?" + urllib.parse.urlencode({"$filter": query})
    items = patiently(address)["Items"]
    return the_only({item["retailPrice"] for item in items if "Windows" not in item["productName"]}, meter)


def patiently(address: str) -> Any:
    """Microsoft answers ten of these questions a minute, for everybody together who comes from the same address."""
    started = time.monotonic()
    while True:
        try:
            with urllib.request.urlopen(address, timeout=30) as answer:
                return json.load(answer)
        except urllib.error.HTTPError as problem:
            if problem.code != 429 or time.monotonic() - started > LONGEST_SECONDS_FOR_A_PRICE:
                raise lab.Problem(f"The price list does not answer: {problem}") from problem
        print("  Microsoft has answered enough questions for this minute. Waiting", file=sys.stderr)
        time.sleep(20)


def the_only(prices: set[float], what: str) -> float:
    if len(prices) != 1:
        raise lab.Problem(f"The price list has {len(prices)} prices for {what}")
    return prices.pop()


if __name__ == "__main__":
    main()

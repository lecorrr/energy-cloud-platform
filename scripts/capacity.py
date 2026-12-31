"""How much one instance of the API answers. The pace of a campaign is built on this number, so it is measured."""

import itertools
import time

import lab

FIRST_RATE = 200
STEP = 100
SECONDS = 8
# Slower than that, and people notice.
LONGEST_P95_MS = 250
# .NET compiles its code again while it runs, so the first thousands of requests take an instance much longer.
WARM_P95_MS = 20
WARM_UP_ROUNDS = 12


def main() -> None:
    customers = int(lab.rows("select count(*) from customers")[0][0])
    pause = "autoscaling.keda.sh/paused-replicas"
    lab.kube("annotate", "scaledobject", "api", "--namespace=energy", "--overwrite", f"{pause}=1")
    try:
        while lab.kube("get", "pods", "--namespace=energy", "--selector=app=api", "--output=name").count("pod/") != 1:
            time.sleep(1)
        warm_up(customers)
        most = measure(customers)
    finally:
        lab.kube("annotate", "scaledobject", "api", "--namespace=energy", f"{pause}-")
    limit = lab.kube(
        "get",
        "deployment",
        "api",
        "--namespace=energy",
        "--output=jsonpath={.spec.template.spec.containers[0].resources.limits.cpu}",
    )
    print(f"\n  One instance with {limit} of a CPU answers {most} requests a second")


def warm_up(customers: int) -> None:
    """The question is what an instance can take that has run for a while."""
    for _ in range(WARM_UP_ROUNDS):
        if lab.percentile(visit(FIRST_RATE // 2, customers).requests_by_ms, 0.95) <= WARM_P95_MS:
            return
    raise lab.Problem(f"After {WARM_UP_ROUNDS * SECONDS} seconds the instance is still slow with hardly anything to do")


def measure(customers: int) -> int:
    print("  requests/s  p50 ms  p95 ms  p99 ms  refused")
    most = 0
    for rate in itertools.count(FIRST_RATE, STEP):
        noticed = visit(rate // 2, customers)
        p50, p95, p99 = (lab.percentile(noticed.requests_by_ms, share) for share in (0.5, 0.95, 0.99))
        print(f"  {rate:10}  {p50:6}  {p95:6}  {p99:6}  {noticed.refused():7}", flush=True)
        if noticed.refused() or p95 > LONGEST_P95_MS:
            break
        most = rate
    return most


def visit(people_per_second: int, customers: int) -> lab.Report:
    before = lab.Report.now()
    lab.ask("POST", "/visits", {"perSecond": people_per_second, "seconds": SECONDS, "customers": customers})
    while True:
        time.sleep(1)
        noticed = lab.Report.now() - before
        if noticed.counts["visited"] + noticed.counts["visitFailed"] >= people_per_second * SECONDS:
            return noticed


if __name__ == "__main__":
    main()

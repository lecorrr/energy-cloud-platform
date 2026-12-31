"""One evening. The schedule for tomorrow comes out, every phone hears about it, and people use the app all the time."""

import datetime
import sys
import time
import zoneinfo
from collections.abc import Callable
from dataclasses import dataclass

import lab

VISITS_PER_SECOND = 100
READINGS_PER_SECOND = 5
TICK_SECONDS = 5
CALM_TICKS = 2
# Even at this pace, and with everything that a drill breaks, an evening comes to its end.
LEAST_TOLD_PER_SECOND = 500
LONGEST_SECONDS_FOR_THE_REST = 900
LONGEST_SECONDS_TO_REST = 420
# Not 1, with which Python ends when something is wrong with the script itself. compare.sh tells them apart.
PROMISE_BROKEN = 3


@dataclass
class Evening:
    phones: int
    version: int
    told: int
    took_seconds: float
    most_pods: int
    noticed: lab.Report


def main() -> None:
    sys.exit(0 if judge(play()) else PROMISE_BROKEN)


def play(not_over: Callable[[], bool] = lambda: False) -> Evening:
    """Lasts until everybody was told and has seen it, or longer if somebody says that it is not over."""
    customers, phones = (
        int(count) for count in lab.rows("select (select count(*) from customers), (select count(*) from phones)")[0]
    )
    if not phones:
        raise lab.Problem("There are no customers yet. Does 'make up' run through?")
    if lab.rows("select 1 from campaigns where finished_at is null"):
        raise lab.Problem("Somebody is being told right now. Try again when that is over")
    wait_for_rest()
    tomorrow = datetime.datetime.now(zoneinfo.ZoneInfo("Europe/Kyiv")).date() + datetime.timedelta(days=1)
    before = last = lab.Report.now()
    started = time.monotonic()
    version = most_pods = visits = 0

    longest_ticks = (LONGEST_SECONDS_FOR_THE_REST + phones // LEAST_TOLD_PER_SECOND) // TICK_SECONDS
    print("  time  instances    told  opened  requests/s  p95 ms  tried again")
    for tick in range(longest_ticks):
        if tick == CALM_TICKS:
            version = lab.ask("POST", "/schedules", {"day": f"{tomorrow}"})["version"]
            print(f"        The grid operator announces when there is no power on {tomorrow:%-d %B}.")
        done = version and finished(version) and not not_over()
        if not done:
            lab.ask(
                "POST", "/visits", {"perSecond": VISITS_PER_SECOND, "seconds": TICK_SECONDS, "customers": customers}
            )
            lab.ask(
                "POST",
                "/readings",
                {"count": READINGS_PER_SECOND * TICK_SECONDS, "perSecond": READINGS_PER_SECOND, "customers": customers},
            )
            visits += VISITS_PER_SECOND * TICK_SECONDS

        time.sleep(max(0.0, started + (tick + 1) * TICK_SECONDS - time.monotonic()))
        report, pods = lab.Report.now(), lab.ready_pods("api")
        most_pods = max(most_pods, pods)
        show(time.monotonic() - started, pods, report - before, report - last)
        last = report
        if done and everybody_has_an_answer(report - before, visits):
            told, seconds = lab.rows(
                f"select told, extract(epoch from finished_at - started_at) from campaigns where version = {version}"
            )[0]
            return Evening(phones, version, int(told), float(seconds), most_pods, report - before)
    raise lab.Problem(f"The evening is not over after {longest_ticks * TICK_SECONDS} seconds")


def wait_for_rest() -> None:
    """Instances that are left over from the last evening would make this one easy."""
    at_rest = int(
        lab.kube("get", "scaledobject", "api", "--namespace=energy", "--output=jsonpath={.spec.minReplicaCount}")
    )
    started = time.monotonic()
    while (pods := lab.ready_pods("api")) != at_rest:
        waited = time.monotonic() - started
        if waited > LONGEST_SECONDS_TO_REST:
            raise lab.Problem(
                f"After {waited:.0f} seconds there are still {pods} instances of the API and not {at_rest}"
            )
        if waited < 1:
            print(
                f"Waiting for an ordinary moment, with {at_rest} instances and not {pods}. That can take four minutes.",
                flush=True,
            )
        time.sleep(3)


def finished(version: int) -> bool:
    try:
        return bool(lab.rows(f"select 1 from campaigns where version = {version} and finished_at is not null"))
    except lab.Problem:
        # A drill has just killed the database. The people in this evening go on, and the next look comes soon.
        return False


def everybody_has_an_answer(noticed: lab.Report, visits: int) -> bool:
    count = noticed.counts
    opened = count["opened"] + count["failed"] + count["sawOldSchedule"] + count["sawWrongSchedule"]
    return (
        opened >= count["told"] - count["toldTwice"]
        and count["visited"] + count["visitFailed"] >= visits
        and count["readingsConfirmed"] + count["readingsFailed"] >= count["readingsSent"]
    )


def show(seconds: float, pods: int, total: lab.Report, tick: lab.Report) -> None:
    per_second = tick.requests_by_ms.total() / TICK_SECONDS
    slow = lab.percentile(tick.requests_by_ms, 0.95)
    print(
        f"{seconds:5.0f}s {pods:10} {total.counts['told']:7} {total.counts['opened']:7}"
        f" {per_second:11.0f} {slow:7} {tick.refused():12}",
        flush=True,
    )


def judge(evening: Evening, most_told_twice: int = 0) -> bool:
    noticed = evening.noticed
    count, requests = noticed.counts, noticed.requests_by_ms
    lost, stored = compare_readings()
    checks = [
        (
            "Told",
            f"{evening.told} of {evening.phones} phones in {evening.took_seconds:.0f} s",
            evening.told == evening.phones,
        ),
        (
            "Told twice",
            f"{count['toldTwice']}" + (f", at most {most_told_twice} are allowed" if most_told_twice else ""),
            count["toldTwice"] <= most_told_twice,
        ),
        ("Saw an old schedule", f"{count['sawOldSchedule']}", count["sawOldSchedule"] == 0),
        ("Saw a wrong schedule", f"{count['sawWrongSchedule']}", count["sawWrongSchedule"] == 0),
        (
            "Got no answer",
            f"{count['failed'] + count['visitFailed']} of {noticed.people_by_ms.total()} people",
            count["failed"] + count["visitFailed"] == 0,
        ),
        ("Confirmed readings", f"{stored} in the database, {lost} lost", lost == 0),
    ]
    print()
    for name, value, holds in checks:
        print(f"  {'ok ' if holds else 'BAD'} {name:<22}{value}")
    lab.table(
        [
            (
                "    Requests           ",
                f"{requests.total()}, p95 {lab.percentile(requests, 0.95)} ms,"
                f" p99 {lab.percentile(requests, 0.99)} ms, {noticed.refused()} had to be sent again",
            ),
            ("    Longest wait", f"{max(noticed.people_by_ms) / 1000:.1f} s from opening the app to seeing everything"),
            ("    Instances", f"up to {evening.most_pods}"),
        ]
    )
    return all(holds for _, _, holds in checks)


def compare_readings() -> tuple[int, int]:
    """How many of the readings that customers have a confirmation for are not in the database, and how many are."""
    confirmed = {(reading["customerId"], reading["id"], str(reading["kwh"])) for reading in lab.ask("GET", "/readings")}
    stored = {tuple(row) for row in lab.rows("select customer_id, id, kwh from readings")}
    return len(confirmed - stored), len(confirmed & stored)


if __name__ == "__main__":
    main()

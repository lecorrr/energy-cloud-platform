# energy-cloud-platform

[![check](https://github.com/lecorrr/energy-cloud-platform/actions/workflows/check.yml/badge.svg)](https://github.com/lecorrr/energy-cloud-platform/actions/workflows/check.yml)

The platform behind the app of Vohnyk, an invented company that sells electricity to 640,000 homes in Ukraine. The app
answers three questions: when will the power be off, what do I owe, and here is my meter reading.

When there is not enough power for everybody, the grid operator switches it off in turns, and announces every evening
who is off when. That goes to every phone at once, and then everybody opens the app. **So the platform causes its own
rush hour, and this is about deciding when it comes:** the number of phones to tell says how many instances there should
be, and the number of instances that really answer says how fast the phones are told.

```mermaid
flowchart LR
    operator([Grid operator]) -->|signed schedule| gateway
    app([App on 60,000 phones]) --> gateway[Envoy Gateway]
    gateway --> api[API<br>2 to 8 instances]
    api --> db[(PostgreSQL<br>primary and standby)]
    notifier[Notifier<br>one sends, one waits] --> db
    notifier -->|who answers?| api
    notifier -->|a message for each phone| push([Push service]) --> app
    keda[KEDA] -->|how many instances<br>does the campaign need?| notifier
    keda -->|scales| api
```

The services are in C# on .NET 10. They run on Kubernetes, and Argo CD keeps the cluster equal to this repository. One
command starts all of it on your computer, on four machines: one for the cluster itself, two for the services and one
for the database. Another one makes the same in AWS or Azure, with Terraform and from nothing, plays an evening there
and takes everything away again. That costs about a dollar.

## What it has been through

Version 0.1.0 on 31 December 2026, in [the pipeline][run]. It ran on one of GitHub's computers with 4 processors and
16 GB of memory, which the cluster, the database and 60,000 simulated phones shared. The second column comes from
another computer of that size:

[run]: https://github.com/lecorrr/energy-cloud-platform/actions/runs/52960948547

| | With the pace | Everybody told at once |
|---|---|---|
| All 60,000 phones know | after 102 s | after 26 s |
| People without an answer after 45 seconds | 0 of 71,500 | 27,167 of 64,000 |
| Longest wait, from opening the app to seeing everything | 5.7 s | 47 s |
| 95 of 100 requests took less than | 147 ms | 881 ms |
| Requests that had to be sent again | 330 | 472,858 |

And once more with the pace, while `make drill` broke one thing after the other:

| Broken in the middle of the evening | What came of it |
|---|---|
| An instance of the API killed | no request had to be sent again |
| The sender killed | the other one went on after 2 s |
| The primary database killed | readings were confirmed again after 10 s, and none was lost. The outages stayed visible |
| A whole machine unplugged, with the sender on it | 179 of 152,832 requests had to be sent again. The next phone was told after 18 s |
| A network policy deleted by hand | Argo CD put it back within a second |

In the end all 60,000 phones knew after 136 seconds, and nobody of 75,000 people was left without an answer. The
pipeline plays this drill for every change.

[docs/measurements.md](docs/measurements.md) and [docs/drill.md](docs/drill.md) have the details, and
[docs/postmortems](docs/postmortems/README.md) what went wrong before it held.

## Run it

Needs Linux, Docker with Compose 2.24 or newer, Python 3.12 or newer, 6 GB of free memory, 4 processors and 15 GB of
disk. The ports 6552 and 8620 to 8624 have to be free. All of them listen on this computer only. `make up` looks at all
of that first. It also needs two settings of the kernel, and says which commands change them if they are missing.

```bash
make up         # four machines, Argo CD, the services and 60,000 customers: about five minutes the first time
make demo       # one evening: the schedule of tomorrow comes out, and everybody opens the app: three minutes
make drill      # the evening again, while an instance, the sender, the database and a machine die: five minutes
make fences     # tries out from inside who can reach whom: a quarter of a minute
make compare    # the evening without the pace: up to eight minutes
```

`make demo` ends with a list of what was promised, and says "ok" or "BAD" for each. `make` lists the other commands.

While it runs, http://argocd.localhost:8624 shows what is installed and whether it is well. Two commands give your
computer back:

```bash
make stop       # keeps everything, and "make up" goes on where it was
make down       # forgets everything in the cluster
```

### A change

`make deploy` takes the working tree as it is, committed or not. It builds the images, pushes them to the local registry
and a commit with their digests to the local Git server, and waits until Argo CD has made the cluster equal to it. Try
`api.replicas.max` in [deploy/energy/values.yaml](deploy/energy/values.yaml).

`make check` is what the pipeline checks as well: format, warnings, 135 tests against a real PostgreSQL, charts,
scripts, Terraform and a search for secrets. It needs only Docker. The pipeline then starts the whole cluster and plays
the evening and the drill.

### In a cloud

```bash
make preflight CLUSTER=aws                              # free: would an evening work in this account?
make account CLUSTER=aws ALARM_EMAIL=you@example.com    # free, once: an alarm about money, a role for the pipeline
gh workflow run evening.yml --field cloud=aws           # about a dollar: a cluster, an evening, a drill, all gone
```

Read [docs/clouds.md](docs/clouds.md) first. It says what an hour costs, what keeps it from costing more, and what is
different in the two.

## What is real and what is not

| Real | Simulated |
|---|---|
| Kubernetes 1.37 with node pools, taints, network policies and pod security | On your computer the four machines are containers. In a cloud they are machines, in three zones |
| The services, the database with its standby, the gateway, the autoscaler | The grid operator, and the push service: it has the address and the messages of Firebase, but always says yes |
| Argo CD, a registry and a Git server, on every change | The phones: a program opens the app for 60,000 people. Each phone would have a connection of its own, here ten requests share one. The app itself comes with 0.5 |
| Terraform, EKS and AKS | A cloud is only there for an evening. No customer ever used it |
| The signatures of the grid operator and the tokens of the customers | Whoever gives out the tokens. Keycloak does that from 0.4 on |

## Where it goes

| Version | |
|---|---|
| 0.1 | One computer, the whole path |
| **0.2** | **Terraform for Azure and AWS, the same applications in both, and what an evening there costs** |
| 0.3 | The pipeline as a gate: signed images, and a cluster that refuses every other one |
| 0.4 | Vault, Keycloak, and an API gateway for partners |
| 0.5 | The app in Flutter, signed and on its way to the stores |
| 0.6 | Azure is gone: the platform goes on in AWS. Goals for reliability, logs, somebody on call |
| 0.7 | Taking over what somebody else has clicked together |

[ARCHITECTURE.md](ARCHITECTURE.md) says what must never happen, what does happen when something fails, and why things
are the way they are.

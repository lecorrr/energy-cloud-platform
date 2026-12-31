# Measurements

Version 0.1.0 on three computers. `make demo`, `make compare`, `make capacity` and `make drill` repeat every one of
them.

| | Processors | Memory | When |
|---|---|---|---|
| The pipeline, on a computer of GitHub | 4 | 16 GB | 31 December 2026, [this run][run] |
| A desktop | 24 | 30 GB | 31 December 2026 |
| The computer on which 0.1.0 was built | 4 | 16 GB | 29 and 30 December 2026 |

The four nodes of the cluster, the database, 60,000 phones and everybody who asks share these processors. Unless it
says otherwise, the numbers are those of the pipeline.

[run]: https://github.com/lecorrr/energy-cloud-platform/actions/runs/52960948547

## One evening

`make demo`: 100 people a second open the app because they want to know, five a second send a meter reading, and after
ten seconds the grid operator announces the outages of tomorrow. Everybody who gets the message opens the app, on
average after 8 seconds. An opened app asks twice: for the outages and for the account.

| | The pipeline | The desktop |
|---|---|---|
| Told | 60,000 of 60,000 phones in 102 s | 60,000 of 60,000 in 104 s |
| Got no answer | 0 of 71,500 people | 0 of 72,000 |
| Waited longest, from opening the app to seeing everything | 5.7 s | 0.4 s |
| Requests | 143,977, up to 1,848 a second | 144,671, up to 1,558 a second |
| 95 of 100 took less than | 147 ms | 14 ms |
| 99 of 100 | 537 ms | 58 ms |
| Sent again | 330, all of them within five seconds, while two instances were starting | 0 |
| Instances of the API | 2 before the announcement, 5 within 25 seconds after it, 8 at the end | up to 6 |

Nobody is told sooner on a larger computer. The pace depends on the number of instances, and that on the size of the
campaign. What a larger computer changes is how long the answers take.

A new schedule is for a tenth of the customers here, and has a tenth of the time to reach them. With 640,000 phones and
20 minutes the load in a second is the same, and lasts longer.

## Everybody at once

`make compare`: the same evening, but the messages leave as fast as they can, and the autoscaler sees nothing but the
CPU. That is also what it looks like when the power fails without a schedule. Both columns are from the computer on
which 0.1.0 was built:

| | With the pace | Everybody at once |
|---|---|---|
| Told | in 107 s | in 26 s |
| Got no answer in 45 seconds | nobody of 72,000 | 27,167 of 64,000, two of 5 |
| Waited longest | 6.8 s | 47 s |
| 95 of 100 requests | 62 ms | 881 ms |
| Requests that had to be sent again | 81 | 472,858 |
| Most instances | 6 | 5 |

The platform survives it and is back to normal 45 seconds later. But the third instance came 30 seconds after the
announcement: the CPU of an instance can never show more than "full", which is 1.4 times as much as the autoscaler
wants, so it adds a few at a time. A better signal would be the number of requests that the gateway refuses.

With the pace the evenings are alike: nobody was left without an answer in this one and in the five drills after it.
Without it they are very different. While this was built, it was 4,931 people in one of them, and 27,167 is the most so
far. It depends on how long the two instances have been running, because .NET compiles the code that is used most once
more while it runs, and with a quarter of a processor that takes its time. The same two instances got the same crowd of
55,000 people three times in a row. 8,217 of them were left without an answer the first time, 4,205 the second and 1,837
the third.

## One instance

`make capacity`: more and more requests for a single instance with a quarter of a processor and 192 MB, once it has
been running for a while.

| Requests a second | Half take less than | 95 of 100 | 99 of 100 | Refused |
|---|---|---|---|---|
| 200 | 2 ms | 3 ms | 5 ms | 0 |
| 300 | 2 ms | 9 ms | 28 ms | 0 |
| 400 | 2 ms | 32 ms | 80 ms | 0 |
| 500 | 3 ms | 52 ms | 76 ms | 0 |
| 600 | 16 ms | 66 ms | 118 ms | 0 |
| 700 | 28 ms | 72 ms | 84 ms | 0 |
| 800 | 72 ms | 492 ms | 802 ms | 563 of 6,400 |

A quarter of a processor is not the same everywhere: the computer on which 0.1.0 was built came to 1,200. So the pace
counts on 400 a second, and uses 60 of 100 of that. The rest is for those who open the app by themselves, and because
during a campaign most of the instances have just started.

## The cluster itself

| | |
|---|---|
| `make up` from nothing, in the pipeline | 4 min 57 s |
| `make up` after the computer went down without warning, on the computer on which 0.1.0 was built | 65 s |
| `make deploy` with a change in the services, there | 60 s |
| Memory at rest, there | 4.2 GB, of which Kubernetes, Argo CD and the operators take 2.5 |
| Memory during the evening | 4.6 GB, 5.0 during the drill, and 5.4 when everybody is told at once |

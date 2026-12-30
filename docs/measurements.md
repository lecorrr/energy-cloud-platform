# Measurements

All of it with version 0.1.0 on 29 December 2026, on a machine with 4 processors and 16 GB of memory. The four nodes of
the cluster, the database, 60,000 phones and everybody who asks shared these four processors, so on a larger computer
the platform is at least as fast. `make demo`, `make compare`, `make capacity` and `make drill` repeat every one of
them.

## One evening

`make demo`, right after the first `make up`: 100 people a second open the app because they want to know, five a second
send a meter reading, and after ten seconds the grid operator announces the outages of tomorrow. Everybody who gets the
message opens the app, on average after 8 seconds. An opened app asks twice: for the outages and for the account.

| | |
|---|---|
| Told | 60,000 of 60,000 phones in 107 seconds |
| Got no answer | 0 of 72,000 people |
| Waited longest | 6.8 seconds, from opening the app to seeing everything |
| Requests | 144,751, up to 1,579 a second. 95 of 100 took less than 62 ms, 99 of 100 less than 145 ms |
| Sent again | 81, nearly all of them while the first instances were added |
| Instances of the API | 2 before the announcement, 5 within 20 seconds after it, 6 at the end, 2 again three minutes after the last phone |

A new schedule is for a tenth of the customers here, and has a tenth of the time to reach them. With 640,000 phones and
20 minutes the load in a second is the same, and lasts longer.

## Everybody at once

`make compare`: the same evening, but the messages leave as fast as they can, and the autoscaler sees nothing but the
CPU. That is also what it looks like when the power fails without a schedule.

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
| 300 | 2 ms | 3 ms | 5 ms | 0 |
| 500 | 2 ms | 8 ms | 23 ms | 0 |
| 700 | 2 ms | 13 ms | 28 ms | 0 |
| 900 | 4 ms | 43 ms | 58 ms | 0 |
| 1,100 | 18 ms | 67 ms | 90 ms | 0 |
| 1,200 | 24 ms | 70 ms | 91 ms | 0 |
| 1,300 | 50 ms | 326 ms | 522 ms | 1,535 of 10,400 |

Another run ended 100 earlier. During a campaign most of the instances have just started, and then 280 requests a second
already take them 20 to 70 ms instead of 3. So the pace counts on 400 a second and uses 60 of 100 of that. The
rest is for those who open the app by themselves.

## The cluster itself

| | |
|---|---|
| `make up` from nothing. Only the images of .NET were there already | 3 min 13 s |
| `make up` after the computer went down without warning | 65 s |
| `make deploy` with a change in the services | 60 s |
| Memory at rest | 4.2 GB, of which Kubernetes, Argo CD and the operators take 2.5 |
| Memory during the evening | 4.6 GB, 5.0 during the drill, and 5.4 when everybody is told at once |

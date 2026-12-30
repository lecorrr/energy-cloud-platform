# The drill

`make drill` plays the evening of `make demo` and breaks five things in the middle of it, each when the one before is
repaired. It ends with the same list of promises, and all of them have to be kept. Only one is softer: up to 1,500
phones may get the message twice, because a sender can end three times between a batch and the note of it.

| What is broken | What people notice | What brings it back | Time |
|---|---|---|---|
| An instance of the API is killed | Nothing | The gateway sends the request to another instance, and Kubernetes starts a new one | none |
| The notifier that sends is killed | Nothing. Some hear of the schedule a little later, and up to 500 get the message twice and see it once | The connection ends, the turn to send with it, and the other notifier takes it | 2 to 3 s |
| The primary database is killed | For a few seconds a reading is not confirmed and the balance is missing. The app asks again by itself. The outages stay visible | The standby takes over. It has every confirmed reading | 5 to 7 s |
| A machine is unplugged, with the sender on it, and while the database answers it | One of 500 requests is lost or waits for its ten seconds, and the app sends it again | The gateway leaves out the instances that fail its health check, and the database ends the silent connection | 19 to 22 s until the next phone is told |
| Somebody deletes a network policy | Nothing | Argo CD compares the cluster with Git and puts it back | up to 1 s |

"Killed" means without a warning, and "unplugged" means that the network cable is pulled first. That is the difference
between a program that dies and a machine that does: the system of the first still closes its connections.

The times are those of five drills on 29 and 30 December 2026. All of them kept every promise. The database is the least
predictable. Killed ten more times, it took 6 to 9 seconds until a reading was confirmed again, and once, in an earlier
drill, 22.

The computer itself went down as well, in the middle of a sixth drill and with a machine unplugged. `make up` took 92
seconds, and the campaign went on where it had stopped.

<details>
<summary>The output of the first one</summary>

```
  time  instances    told  opened  requests/s  p95 ms  tried again
    5s          2       0       0         201       7            0
   10s          2       0       0         199       6            0
        The grid operator announces when there is no power on 30 December.
   15s          2    1200     276         294      13            0
   20s          5    3360    1141         555      19            0
        An instance of the API is killed: 0 requests had to be sent again.
        The notifier that sends is killed: another one goes on after 2 s.
   25s          5    5840    2480         787      48           32
   30s          5    6340    3943         974    2479         1097
        The primary database is killed: readings are confirmed again after 7 s, 1129 requests had to be sent again, 0 of them about the outages.
   35s          5    7340    5507         830      64            0
   40s          5    7340    6230         504      33            0
   45s          5    7340    6705         425   10001          171
   50s          5    7340    7043         348      54           57
   55s          5    9140    7625         449      57           49
   60s          5   10940    8710         637      45            0
        A machine is switched off: another notifier goes on after 20 s, 277 requests had to be sent again, the last one after 19 s.
        Somebody deletes a network policy: Argo CD puts it back after 0 s.
   65s          5   12380   10114         769      27            0
   71s          3   14180   11608         784      82            0
   75s          5   16340   13377         878     160            0
   80s          5   19200   15368        1049      80            0
   85s          5   21700   17741        1155      99            0
   90s          5   25200   20485        1300      99            0
   95s          5   28053   23353        1355      82            0
  100s          5   30700   26182        1269     269            0
  105s          7   34700   29308        1522     114            0
  110s          7   38700   32815        1609     134            0
  115s          7   43200   36664        1738     216            0
  121s          7   47200   40641        1805     254            0
  125s          7   51200   44758        1848     286           59
  130s          7   55560   48902        1867     282            0
  135s          7   59700   53092        1903     178           75
  140s          7   60000   56342        1342      77            0
  145s          8   60000   58076         694      24            0
  150s          8   60000   59018         377      46            0
  155s          8   60000   59496         191      41            0
  160s          8   60000   59743          99      46            0
  165s          8   60000   59888          58      41            0
  170s          8   60000   59958          28      16            0
  175s          8   60000   59998          16      11            0
  180s          8   60000   60000           1       7            0

  ok  Told                  60000 of 60000 phones in 125 s
  ok  Told twice            0, at most 1500 are allowed
  ok  Saw an old schedule   0
  ok  Saw a wrong schedule  0
  ok  Got no answer         0 of 73500 people
  ok  Confirmed readings    1275 in the database, 0 lost
      Requests             149296, p95 178 ms, p99 442 ms, 1540 had to be sent again
      Longest wait         12.0 s from opening the app to seeing everything
      Instances            up to 8

  An instance of the API is killed   0 requests had to be sent again
  The notifier that sends is killed  another one goes on after 2 s
  The primary database is killed     readings are confirmed again after 7 s, 1129 requests had to be sent again, 0 of them about the outages
  A machine is switched off          another notifier goes on after 20 s, 277 requests had to be sent again, the last one after 19 s
  Somebody deletes a network policy  Argo CD puts it back after 0 s
```

</details>

## What it does not show

- **The loss of the machine with the database.** There is only one, with both instances on it. A cluster in a cloud has
  one in every zone, from version 0.2 on.
- **The loss of the machine `system`.** The platform goes on as it is, but nothing scales, nothing is replaced and the
  database does not change its primary, because all of that needs the Kubernetes API. Here it has one instance. The
  clouds run three.
- **Two machines, one after the other.** When the first one is back, the API stays on the second until the autoscaler
  spreads it again in the next evening. If the second goes before that, nobody gets an answer for 80 seconds.
- **The loss of everything.** That is version 0.6.

## By hand

While `make demo` runs, in another terminal:

```bash
docker compose exec system kubectl get pods --namespace energy --output wide --watch
docker compose exec system kubectl logs --namespace energy --selector app=notifier --follow
docker compose stop apps-2
docker compose start apps-2
```

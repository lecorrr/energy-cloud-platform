# The drill

`make drill` plays the evening of `make demo` and breaks five things in the middle of it, each when the one before is
repaired. It ends with the same list of promises, and all of them have to be kept. Only one is softer: up to 1,500
phones may get the message twice, because a sender can end three times between a batch and the note of it.

| What is broken | What people notice | What brings it back | Time |
|---|---|---|---|
| An instance of the API is killed | Nothing | The gateway sends the request to another instance, and Kubernetes starts a new one | none |
| The notifier that sends is killed | Nothing. Some hear of the schedule a little later, and up to 500 get the message twice and see it once | The connection ends, the turn to send with it, and the other notifier takes it | 2 to 3 s |
| The primary database is killed | For a few seconds a reading is not confirmed and the balance is missing. The app asks again by itself. The outages stay visible | The standby takes over. It has every confirmed reading | 5 to 10 s |
| A machine is unplugged, with the sender on it, and while the database answers it | One of 500 requests is lost or waits for its ten seconds, and the app sends it again | The gateway leaves out the instances that fail its health check, and the database ends the silent connection | 18 to 22 s until the next phone is told |
| Somebody deletes a network policy | Nothing | Argo CD compares the cluster with Git and puts it back | up to 1 s |

"Killed" means without a warning, and "unplugged" means that the network cable is pulled first. That is the difference
between a program that dies and a machine that does: the system of the first still closes its connections.

The times are those of seven drills between 29 and 31 December 2026, on [three computers](measurements.md). All of them
kept every promise. The database is the least predictable. Killed ten more times, it took 6 to 9 seconds until a reading
was confirmed again, and once, in an earlier drill, 22.

The computer itself went down as well, in the middle of a sixth drill and with a machine unplugged. `make up` took 92
seconds, and the campaign went on where it had stopped.

<details>
<summary>The output of the pipeline</summary>

```
  time  instances    told  opened  requests/s  p95 ms  tried again
    5s          2       0       0         201      43            0
   10s          2       0       0         198       3            0
        The grid operator announces when there is no power on 1 January.
   15s          2    1200     288         311      25            0
   20s          5    1920     899         422      20            0
        An instance of the API is killed: 0 requests had to be sent again.
        The notifier that sends is killed: another one goes on after 2 s.
   26s          5    3637    1695         536      88           12
   31s          5    4040    2100         559    3192          990
        The primary database is killed: readings are confirmed again after 10 s, 1005 requests had to be sent again, 0 of them about the outages.
   36s          5    5040    3398         655     722            3
   40s          5    5540    4101         554      24            0
   45s          5    5540    4486         369      48            0
   50s          5    5540    4743         350   10001          140
   55s          5    6260    4977         305      53           39
   60s          5    7700    5751         511      47            0
   65s          5    9500    6958         691      23            0
        A machine is switched off: another notifier goes on after 18 s, 179 requests had to be sent again, the last one after 17 s.
        Somebody deletes a network policy: Argo CD puts it back after 1 s.
   70s          5   10580    8290         737      58            0
   76s          3   12380    9529         691     276            0
   80s          5   14180   11154         813     998          144
   85s          5   17040   12978        1012      74            0
   90s          5   20040   15401        1163      57            0
   95s          5   23040   18085        1273     141            0
  100s          5   26040   20916        1349     117            0
  105s          5   29040   23830        1369      90            0
  111s          5   31720   26410        1286     485          113
  116s          7   34815   29586        1525     962          545
  120s          7   38540   32773        1501     159            0
  126s          7   42540   36241        1595      87            0
  131s          7   46540   39959        1698     498            0
  136s          7   50540   43818        1715     296            0
  140s          7   54766   47699        1788     180            0
  146s          7   59040   51769        1832     189            0
  150s          7   60500   55557        1713      99            0
  155s          7   60500   57564         869      44            0
  160s          8   60500   58704         456      31            0
  165s          8   60500   59345         256      43            0
  170s          8   60500   59658         125      36            0
  175s          8   60500   59835          71      42            0
  180s          8   60500   59944          44       7            0
  185s          8   60500   59992          19      55            0
  190s          8   60500   60000           3      40            0

  ok  Told                  60000 of 60000 phones in 136 s
  ok  Told twice            500, at most 1500 are allowed
  ok  Saw an old schedule   0
  ok  Saw a wrong schedule  0
  ok  Got no answer         0 of 75000 people
  ok  Confirmed readings    1325 in the database, 0 lost
      Requests             152832, p95 263 ms, p99 916 ms, 1986 had to be sent again
      Longest wait         12.0 s from opening the app to seeing everything
      Instances            up to 8

  An instance of the API is killed   0 requests had to be sent again
  The notifier that sends is killed  another one goes on after 2 s
  The primary database is killed     readings are confirmed again after 10 s, 1005 requests had to be sent again, 0 of them about the outages
  A machine is switched off          another notifier goes on after 18 s, 179 requests had to be sent again, the last one after 17 s
  Somebody deletes a network policy  Argo CD puts it back after 1 s
```

</details>

## What it does not show

- **The loss of the machine with the database.** In the lab there is only one, with both instances on it. A cloud has
  one in every zone, but the drill does not break it there either.
- **The loss of the machine `system`.** The platform goes on as it is, but nothing scales, nothing is replaced and the
  database does not change its primary, because all of that needs the Kubernetes API. In the lab that has one instance.
  The clouds run it themselves, several times.
- **Two machines, one after the other.** When the first one is back, the API stays on the second until the autoscaler
  spreads it again in the next evening. If the second goes before that, nobody gets an answer for 80 seconds.
- **The loss of everything.** That is version 0.6.

## In a cloud

`make drill CLUSTER=aws` breaks the same five things, but nobody can pull a cable there. A pod takes the network of its
own machine away instead, which for everybody else is the same. That machine never comes back. Karpenter starts another
one for the pods that were on it.

## By hand

While `make demo` runs in the lab, in another terminal:

```bash
docker compose exec system kubectl get pods --namespace energy --output wide --watch
docker compose exec system kubectl logs --namespace energy --selector app=notifier --follow
docker compose stop apps-2
docker compose start apps-2
```

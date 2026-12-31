# Architecture

One idea carries the rest: **this platform causes its own rush hour, so it decides when that comes.** A new outage
schedule goes to every phone, and everybody who hears about it opens the app. So the number of phones to tell decides
how many instances of the API there should be, and the number of instances that really answer decides how fast the
phones are told. If the instances come late, telling everybody takes longer. Nothing breaks.

Six things must never happen, whatever breaks:

1. Somebody who was told about a schedule opens the app and sees an older one.
2. A meter reading that a customer has a confirmation for is lost, or counted twice.
3. A customer sees or changes anything of another.
4. Anybody but the grid operator decides what the customers are told.
5. A campaign stops halfway, and nobody goes on with it or hears of it.
6. Our own pushes push everybody else out of the app.

What it is built for:

| | |
|---|---|
| How much | 640,000 households. A new schedule reaches all of them in 20 minutes, which is 1,000 requests a second. The cluster on your computer has a tenth of the phones and a tenth of the time, so the load in a second is the same |
| How fast | 95 of 100 requests are answered within 100 ms while everybody is being told |
| How reliable | Whoever opens the app gets an answer, if need be because the app tries again by itself. An instance, a database or a whole machine may die meanwhile |
| After the loss of the primary database | No confirmed reading is lost. For 5 to 25 seconds nobody gets a new confirmation or sees the balance. The outages stay visible |

## What there is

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

| Project | What it does | May use |
|---|---|---|
| `src/Common` | What every service does the same way: settings, logs, health, Kyiv time | nothing here |
| `src/Api` | Takes schedules from the grid operator and readings from customers. Answers when there is no power, and what somebody owes | `Common`, its own rights in the database |
| `src/Notifier` | Tells the phones about a new schedule, and the autoscaler how many instances of the API that takes | `Common`, its own rights in the database |
| `src/Schema` | The tables, as SQL migrations. Runs before every deployment, as the owner of the database | `Common` |
| `outside` | Everything that is not ours: the grid operator, the push service, 60,000 phones and their owners | `Common`, for the days and the queues |

The services know each other only through the tables. Each has a database role that can do what its work needs and
nothing else: the notifier cannot read a balance, and the API cannot see the address of a phone.

Inside `Api` a folder is a feature (`Schedules`, `Accounts`, `Readings`) with its routes and its SQL. None uses
another.

### One schedule, from the grid operator to the phone

1. The grid operator posts the hours of all twelve queues for one day, signed. The API checks who it is from, and that
   the message is complete and possible: a queue that is missing would read as "power all day".
2. The schedule gets the next version and is kept forever. The one that was *issued* last counts, however late an older
   one arrives.
3. The notifier starts a campaign for the queues where the hours have changed. The others hear nothing, because nothing
   is new for them.
4. KEDA asks the notifier how many instances the campaign needs, and starts them.
5. The notifier asks every instance of the API whether it is well, and sends as many messages in a second as those can
   take. After each batch it writes down how far it is.
6. The push says "30.12 без світла: 08:00-11:30" and carries the version. The app asks for the outages of its queue *at
   least* in this version. An instance that does not have it yet looks into the database before it answers.

Every instance keeps the answers for the twelve queues in memory. So the question that everybody asks at the same time
does not touch the database, and is still answered when the database is away.

## Who runs where

A cluster has three kinds of machines, and everything in it says on which kind it belongs.

| Pool | What runs there | Why apart |
|---|---|---|
| `system` | Kubernetes itself, name lookups, Argo CD, the operators | Has to be well when the others are not |
| `apps` | The gateway and our services | They come and go with the load, and so do the machines in a cloud |
| `data` | PostgreSQL | It has the disks, and nobody next to it takes its memory |

`system` and `data` have a taint, so whatever does not say that it belongs there goes to `apps`. If both instances of
the gateway ran on one machine, they would be lost together. So they refuse to share one, and so do the notifiers. The
instances of the database do not even share a zone, where there are any.

On your computer there are four machines, and that is it. In a cloud Karpenter starts one when a pod finds no place, and
takes it away when it has been empty for five minutes.
[deploy/platform/machines](deploy/platform/machines/values.yaml) says how many processors a pool can have at most, which
is also what it can cost at most.

`make fences` tries out from inside the pods who can reach whom:

| From | To |
|---|---|
| The gateway | the API |
| The API | the database |
| The notifier | the database, the API, the push service |
| The autoscaler | the notifier |
| The migrations | the database |
| The database | its other instance, and the Kubernetes API, which knows who is the primary |

Everything else is refused, the internet included. Our services get no token for the Kubernetes API and cannot write to
their own file systems, and the namespace does not let a pod in that wants to be root.

## The same in three places

Argo CD installs the same charts on your computer, in AWS and in Azure. What a cluster has to say about itself is in two
places. What is known before is in `deploy/clusters/<name>`, for example what its load balancer is called. What is only
known once it is there, such as addresses and the digests of the images, goes to Argo CD's first application when that
is installed, and it hands it on. [docs/clouds.md](docs/clouds.md) lists what is different.

A cloud has three layers. Each has its own life and its own rights:

| | What it makes | Who applies it | How long it lives |
|---|---|---|---|
| `cloud/<name>/account` | Roles, the trust in this repository's pipeline, an alarm about money | A person at a desk, who reads the list first | As long as the account |
| `cloud/<name>/cluster` | A network, a cluster, a registry, and a machine for the outside world | The pipeline, with one of those roles | An evening |
| `deploy` | What runs in the cluster | Argo CD | As long as the cluster |

So the pipeline can make a cluster but cannot give anybody a right, itself included. And nothing that runs in the
cluster has a role in the cloud.

HTTPS ends at the gateway in all three, with a certificate that `scripts/secrets.sh` makes. The load balancers of the
clouds only pass the bytes on.

## How a change gets there

Argo CD makes the cluster equal to this repository and takes back whatever somebody changes by hand. It installs itself
too. `deploy/root` lists the applications in the order in which they start; `deploy/clusters/<name>` says what is
different about one cluster.

Our own chart belongs to a project of Argo CD that may only touch the namespace `energy`, and there neither rights nor
secrets. The charts of others are in this repository as they were released, so what runs is what a commit says, and an
update can be read before it happens.

Our images are named by their digest. Those inside the charts of others still have a version only, until 0.3. The local
registry and Git server are there so that a change can be tried without publishing it. A cluster in a cloud reads from
GitHub, and only the commit that it was started with.

Argo CD finishes what it has begun before it looks at anything newer. A deployment that never becomes healthy would keep
its own repair out, so `scripts/wait.sh` stops whatever has been overtaken.

## When something fails

| What fails | What happens |
|---|---|
| **The database** is away | Outages are still answered. Accounts and readings get "try again", after 5 seconds at the latest and at once when 60 of them are waiting. The notifier waits, and goes on after the last batch that it could write down |
| … is slow | A statement is given up after 5 seconds, and its connection with it |
| … confirms, and dies | The other instance has the reading, or it would not have been confirmed |
| … has only one instance left | It confirms nothing until a second one is back. In a cloud there are three, in three zones |
| **The grid operator** sends the same message twice | It is the same schedule. Its id decides |
| … sends an old schedule late | It is kept and never shown. When it was issued decides |
| … is somebody else | 401. The signature covers the id, the time and the content, and is valid for 5 minutes |
| **The push service** is away or slow | Three more tries after 1, 3 and 9 seconds, then the same phones once more. The campaign does not go on without them, unless there is a newer schedule by then |
| … took a message, and we do not hear of it | The phone gets it twice and shows it once: the second replaces the first |
| … says that a phone no longer has the app | The phone is deleted. An unknown address or project is a 404 as well, and deletes nobody |
| **An instance of the API** dies | The gateway sends its requests to another one |
| … is slow | It gets fewer requests than the others, and no more than 100 at once |
| **The notifier** dies while it sends | The other one takes the turn and goes on after the last batch that was written down. Up to 500 phones get the message again, and show it in place of the first |
| **A machine** disappears | The gateway notices after 4 to 8 seconds, the notifier with its next batch, the database after 15 seconds. Kubernetes needs 50 until it calls the machine lost, and 30 more until it starts new pods elsewhere. The API is then on one machine, until the autoscaler spreads it over both again in the next evening. The second gateway and the second notifier wait for another machine, which only a cloud has |
| **Everybody comes at once**, because the power went out without a schedule | The instances that are there go on answering as fast as they can. The gateway refuses the rest, and the app tries again, later each time. The autoscaler sees only the CPU and adds one or two instances every half a minute. This is where the version is weakest, see [the measurements](docs/measurements.md#everybody-at-once) |
| **KEDA** or the metrics are away | The number of instances stays. The notifier sends as fast as these can take it |
| **Argo CD**, Git or the registry are away | Nothing changes, and nothing can be changed |
| **An evening in a cloud** breaks off | Whatever costs money is taken away by the next step, by a second job on another computer, or by the one that looks every night. Things have a tag, so what Terraform does not know is found as well |
| … while Terraform works | It leaves its lock behind. `make down` breaks it: whoever still works on this evening has to stop now |

`make drill` does it to an instance, the sending notifier, the primary database and a whole machine, all in one evening,
see [docs/drill.md](docs/drill.md).

## Decisions, and what they cost

**A message for each phone, not one to a topic.** Firebase would send a topic by itself, as fast as it can. Then it
decides about our load. The price is a request for each phone, and that we have to know every phone.

**The sender is one, and its turn is a lock in PostgreSQL.** There is no message broker that has to be run, and no
question of who sends which part. The lock ends with the connection, and whoever has lost it cannot write down any
progress. The price is that one instance has to be fast enough. It sends 500 messages a second, and up to 3,000 if it is
let. But the push service on your computer answers at once, and how fast Firebase is has to be measured there.

**Two instances of the database have a reading before it is confirmed.** The price is a few milliseconds for each
reading, and that writing waits when there is no second instance.

**Readiness is about the instance and never about the database.** If it were, all instances would leave at the same
time when the database does, with everything that they could still answer from memory.

**What needs the database gets 60 of the 100 places in an instance.** When the database is silent, everybody who needs
it waits, and there has to be room for those who only ask when there is no power, see
[the postmortem](docs/postmortems/07-the-answers-that-needed-no-database.md). The price is that an instance refuses
accounts earlier than it would have to.

**Request and limit of the API's CPU are equal.** An instance then takes the same load wherever it runs, and the pace
can count on it. The price is that it cannot use what the machine has left.

**The services are compiled while their images are built.** Otherwise .NET does that when code is needed for the first
time, and a campaign begins with instances that have just started. When two of them get 200 requests a second at once,
95 of 100 take up to 200 ms in the first five seconds, and it was up to 630. The price is 5 MB for each image.

**The gateway refuses first, the instance second.** An instance that has to refuse thousands of requests a second has no
time left to answer any, see [the postmortem](docs/postmortems/05-the-instances-that-only-said-no.md). The price is that
the gateway has to know how much an instance takes at once.

**SQL by hand instead of an object mapper.** There are fewer than twenty statements, and what matters about them is in
the SQL: the order of versions, one reading at a time, what has changed since the last campaign. The database checks its
own rules as well: no two outages of a queue overlap, a reading has one id.

**K3s in four containers, not a tool that makes a cluster.** The machines have a size, a pool, an address and a cable
that can be pulled. The price is a Compose file of 120 lines, and that Kubernetes has to be told how small they are.

**A cluster in a cloud lives for an evening.** Two that stay would cost more than a thousand dollars a month and prove
the same. It also means that the whole way from an empty account is walked every time, and does not grow over. The price
is half an hour before the first pod runs, and that nobody sees here what comes with age, such as an upgrade of
Kubernetes.

**Amazon and Microsoft run the machines, the disks and the network.** EKS Auto Mode and AKS node auto-provisioning are
both Karpenter, so one file describes the machines of both. Otherwise there would be five more things to install, each
with a role in the cloud. The price is 12 percent on every machine in AWS, and that nobody can log into one.

**No module that hides which cloud it is.** The two share their order and their names, and below that hardly a line.
What they have in common is a layer above, in the charts. The price is that a change to both is written twice.

**The Kubernetes API answers one address**, that of whoever runs the evening. Without a way in from outside at all, the
pipeline would need a computer inside the network. The price is that somebody else has to say where they are first.

**One NAT gateway for three zones.** What runs does not need it: images are there, and the push service is in the same
network. A cluster that stays, with a push service on the internet, would need three, for 75 dollars a month more.

## Who could want to do harm

| Who | What stops them |
|---|---|
| A stranger who wants to frighten a city with a false schedule | The signature of the grid operator, compared in constant time |
| A customer who is curious about a neighbour | The customer is taken from the signed token. No path and no body can name another one |
| Somebody who sends requests until nothing answers | Limits for what is worked on at once, at the gateway and in each instance; 64 KB for a schedule; one look into the database for everybody who asks for an unknown version |
| Whoever breaks into a service | No shell, no root, no Kubernetes token, no way to the internet, and a database role that can do little |
| Whoever can write to Git | Can deploy. So the main branch is where the review has to be |
| Somebody with a pull request against the pipeline | Only `main` gets the environments `aws` and `azure`, and with them the role. The roles know this repository by its number, because names can be given to somebody else |
| Whoever gets hold of the pipeline's role | It is good for an hour, in AWS in one region and in Azure in one group of resources. They can spend money there, as much as the quota of the account allows. They cannot give a right to anybody, and cannot read or change the state in which the rights are. In AWS the machines of other projects in that region are within their reach as well. The role keeps our own scripts away from those, but only an account of its own would keep out somebody who means it |

What is missing here, and comes with a later version: the keys are in Kubernetes secrets that a script makes (0.4), and
so is the authority behind the certificate, which no real phone would trust; tokens are signed by the simulator (0.4);
images are not signed (0.3).

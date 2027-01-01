# An evening in a cloud

The platform of your computer, in EKS in Frankfurt or in AKS in Warsaw. It lives for about an hour: a network and a
cluster are made from nothing, Argo CD installs the same applications from the same commit, the evening and the drill
are played, and everything is taken away again.

## What it costs

List prices on 31 December 2026, without credits. `make cost` counts what is really there while an evening is running.

| An hour at rest | AWS | Azure |
|---|---|---|
| The Kubernetes API | $0.10 | $0.00 |
| Seven machines with two processors each | $0.68 | $0.77 |
| … and that Amazon looks after six of them | $0.07 | |
| Load balancer, public addresses, the way out | $0.10 | $0.04 |
| Disks | $0.03 | $0.05 |
| **Together** | **$0.98** | **$0.86** |

Azure adds $0.17 a day for the registry. When the evening is at its height there can be one or two machines more.

Seven machines: one for the system, two for our services, three for the database, one for the outside world. There can
never be more than two of the first, four of the second and three of the third, see
[deploy/platform/machines](../deploy/platform/machines/values.yaml).

## Once for each cloud

You need Terraform, the [GitHub CLI](https://cli.github.com) and the cloud's own tool. The preflight says which of them
is missing or too old, and asks the cloud only things that are free.

```bash
aws login --region eu-central-1                         # or: az login
make preflight CLUSTER=aws                              # would an evening work in this account?
make account CLUSTER=aws ALARM_EMAIL=you@example.com    # Terraform shows a list and asks
```

Sign in to AWS through the region of the evening, wherever your other projects are. The sign-in is renewed every quarter
of an hour, and Terraform asks for that in the region in which it works.

`make account` makes what stays between two evenings, and costs less than a cent a month: a place for the state of
Terraform, an alarm when a month costs more than 3, 6 or 10 dollars, and the role with which the pipeline of this
repository signs in. GitHub gets no key, only the name of that role.

## An evening

```bash
gh workflow run evening.yml --field cloud=aws
gh run watch
```

The results are on the page of the run. With `--field phones=640000` everybody is told. The evening and the drill then
take 20 minutes each instead of two, and the whole run costs about two dollars.

`gh run cancel` stops it in the middle. The cluster is then taken away as well. GitHub gives a job only five minutes for
that, and the second job does the rest.

It can be started at your desk as well. That needs Docker and `kubectl`, and then every command of the lab works with
`CLUSTER=aws` after it. From `make up` until the end of `make down` it costs money:

```bash
make up CLUSTER=aws                    # 20 to 25 minutes
make demo CLUSTER=aws
make cost CLUSTER=aws
make down CLUSTER=aws                  # 10 to 15 minutes
```

## What keeps it from costing more

| What could happen | What stops it |
|---|---|
| The evening fails in the middle | `make down` is a step that always runs, and every step before it has a limit |
| The computer that runs it disappears | A second job on another one takes everything away |
| `make down` misses something that Terraform does not know | At the end it looks for everything with the tag of an evening, and deletes what it finds |
| Somebody starts an evening at a desk and forgets it | Every night a job looks for leftovers, takes them away, and fails, so that GitHub writes an email |
| The autoscaler goes mad | Each pool has a limit. All of them together are nine machines |
| All of that fails | The alarm about the month, which counts everything in the account |

## When there are no more evenings

What `make account` has made can stay. It costs less than a cent a month, and only this repository can use it. But the
job that looks every night fails when it can no longer sign in, for example when a free trial is over. So take that
cloud off its list, or switch the job off:

```bash
gh variable set CLOUDS --body '["aws"]'     # look only in AWS from now on
gh workflow disable night.yml               # do not look anywhere
```

## The same thing twice

| | AWS | Azure |
|---|---|---|
| Kubernetes 1.37 | EKS with Auto Mode | AKS with node auto-provisioning |
| Who starts machines | Karpenter, run by Amazon. No machine is there before a pod needs it | The same Karpenter, run by Microsoft. One machine for the system is always there |
| Addresses of pods | From the network of the cloud, like machines | Their own. Whoever is outside of the cluster sees the machine |
| Network policies | Amazon's agent on each machine. It compares the address of a service before that is translated | Cilium. It knows the Kubernetes API only because that has a subnet of its own |
| Names are looked up | On the machine itself | In pods |
| The load balancer | Sends straight to the pods of the gateway | Sends to the machines that say the gateway is on them |
| Disks of the database | EBS gp3, encrypted, in the zone of the pod | Standard SSD, encrypted, in the zone of the pod |
| Who somebody is in the cluster | A role in IAM, by an access entry | Somebody in Entra ID, by a role in Azure. There is no other way in |
| Who the pipeline is | A role that trusts GitHub's token | A managed identity that trusts GitHub's token |
| The state of Terraform | A bucket. The lock is a file beside it | A storage account without keys. The lock is a lease |
| An empty account becomes ready | At once | After seven services have been registered |

What is different in the code is in [cloud/aws](../cloud/aws), [cloud/azure](../cloud/azure),
[deploy/clusters](../deploy/clusters) and [deploy/platform/machines](../deploy/platform/machines). Our own chart does
not know in which cloud it is.

## What an evening does not show

What only comes with time: an upgrade of Kubernetes, a disk that gets full, a certificate that runs out, machines that
are replaced after two weeks. And what a permanent cluster would need and an evening does not: a NAT gateway in every
zone, the logs of the Kubernetes API, a backup of the database outside of the cluster. The last one comes with 0.6.

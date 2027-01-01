# Changelog

## 0.2.0, not released yet

The same platform in two clouds, for an evening at a time.

- **Terraform for EKS and AKS**, from an empty account to a cluster with three pools of machines in three zones. What
  stays between two evenings is free and applied by a person. What costs money comes and goes with the pipeline, which
  cannot give a right to anybody.
- **An evening in a cloud is one workflow:** a cluster from nothing, the evening, the drill, what it has cost, and
  everything is taken away again, also when a step fails or the computer that runs it disappears. Every night a job
  looks for what may be left.
- **Argo CD installs the same commit in all three places.** What a cluster has of its own is in `deploy/clusters`.
- HTTPS between the phones and the gateway. The simulated phones hang up one by one now. Before that, thousands of them
  did it at the same moment every 15 seconds, which no crowd does, and came back together.
- A deployment that never becomes healthy no longer keeps its own repair out.
- `make up` no longer fails on a busy computer. It used Argo CD's own kinds before the cluster offered them, see
  [the postmortem](docs/postmortems/09-the-kind-that-came-too-late.md).
- The drill no longer ends with an error when it asks the database a question in the moment in which it has just killed
  it.
- `local` is only the lab now. `scripts` works with every cluster, and `outside` is the world around it. Passwords and
  keys have moved as well, so `make down` comes before this version, and `make up` after it.

## 0.1.0

The first version: one computer, and the whole path from the grid operator to the phone.

- **A schedule reaches 60,000 phones at the pace that the platform can take.** The autoscaler learns from the notifier
  how many instances the campaign needs, before anybody has opened the app.
- **Four machines in three pools on one computer.** Argo CD installs everything from this repository, itself included.
- **An evening, a drill and a comparison**, each with one command and a result that one can check.
- Eight things went wrong on the way to this version. What they were is in
  [docs/postmortems](docs/postmortems/README.md).

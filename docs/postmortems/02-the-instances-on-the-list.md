# 02 The instances on the list

The sender now went on after a machine was lost, and made everything worse. Requests took ten seconds or got no answer,
for as long as the campaign lasted, and the platform did not recover even when five instances were back.

## Why

The notifier counted the instances of the API to know how fast it may send. It counted those that Kubernetes listed, and
Kubernetes keeps the pods of a dead machine on its list for 50 seconds. So the phones were told at the pace of five
instances while two or three had to answer.

These then had more than they could do. Every request took longer, so they looked as busy as before when the others came
back, and people who had waited in vain tried again. A platform can stay down after the reason is gone.

## What has changed

- The notifier asks every instance itself before each batch, and only those count that answer within a second. One that
  is alive and overloaded does not count either, so the pace falls when the platform gets slow, whatever the reason.
- `Only_the_instances_that_answer_count` has one instance that is gone and one that is too slow.
- The gateway asks as well, every two seconds, and sends nobody to an instance that failed twice.
- The lookup of names, which everything needs, ran on one of the machines that come and go. It moved to the pool
  `system` before the drill hit it.

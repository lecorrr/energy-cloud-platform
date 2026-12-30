# 03 The check that failed everybody

The gateway got a health check, so that it would leave out the instances of a dead machine. The next drill looked as if
nothing had changed: for half a minute requests went to instances that did not exist.

## Why

The gateway asked for the host `*`, because the route is for every host. That is no name, and each instance refused it
with 400. So every instance was ill. When that many are, the gateway assumes that the check is wrong and sends requests
to all of them again, which is reasonable: it usually is.

Nothing said so. The policy was "Accepted", the instances were "Ready", the page of Argo CD was green. Only the
gateway's own list had `failed_active_hc` behind every address.

## What has changed

- The check asks for the host `api`.
- With the cable pulled under a steady load of 400 requests a second, 162 requests went wrong, all of them in the first
  seconds, and the rest of the time none.

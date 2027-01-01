# 09 The kind that came too late

`make up` had worked on every computer, and in the pipeline as well. Then it ended there after one minute: *no matches
for kind "AppProject"*. The same commit, started again, would have worked.

## Why

Argo CD brings kinds of its own, and the script sent the first things of these kinds right after it. A cluster takes a
new kind at once, but offers it only a moment later. On a quiet computer that was half a second, a little less than the
next command needed to start. With every processor busy it was 2.7 seconds.

A cloud could have made it worse. Kubernetes has a setting for clusters with several API servers that holds a new kind
back for five seconds, until all of them know it. In the lab, with `--kube-apiserver-arg=apiserver-count=2`, it took
seven seconds until the cluster offered these kinds. An evening in a cloud would have ended there, after a quarter of an
hour that is paid for.

## What has changed

- What needs Argo CD's kinds is sent again until the cluster takes it. The script for the clouds already did that for
  the kinds of machines, and nobody had asked where else it was true.
- The same goes for the parts that the cluster installs by itself while it starts. `make up` changed them without asking
  whether they were there yet.

# 04 The million

`requestsPerSecondPerPod: 1000000`, for an experiment. The new notifier did not start: *1e+06 is not a valid value for
Int32*.

## Why

Helm reads every number in a file with settings as a floating point number, and writes a large one the way such numbers
are written. Up to 999,999 nobody notices.

Nothing broke. The new instance never became ready, so the two old ones stayed, and customers were told with the old
settings. But `make deploy` said "Waiting for energy" and nothing else.

## What has changed

- Whole numbers go through `int` in the templates, and `make check` looks for the other kind in everything it renders.
- `make deploy` says which pod does not start, while it waits.

# 06 The crowd that fell over first

`make compare` tells everybody at once, to show what the pace is good for. One evening the platform held and the crowd
did not: the program that plays the 60,000 phones ended with the words **"Out of memory."** It had used little more than
half of its 1.5 GB.

## Why

The gateway was busy and took longer to answer. Every request that waited had a connection of its own, so within two
seconds 3,000 open connections became 11,000, and soon as many as one program may have open files, 20,000 on that
machine. Then .NET wanted one more thread. It needs a file for that as well, got none, and calls that "out of memory".

The first explanation was wrong. With another garbage collector two runs went well, but only because the connections
happened to stay below the limit. The third one ended the same way. What helped was to let the program write down every
two seconds what it has: 216 MB of objects, and 11,146 files. The proof was a run in which it could open only 1,200. It
ended with 35 MB.

## What has changed

- The crowd has 5,000 connections. Whoever finds none free waits for one while the ten seconds until they give up are
  running, as in the queue of a server that is full.
- `make compare` expects broken promises, because it shows what happens without the pace. Now it tells them apart from a
  tool that is broken. Before, both ended well.

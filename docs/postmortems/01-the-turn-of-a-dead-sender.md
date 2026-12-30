# 01 The turn of a dead sender

A machine was switched off while the notifier on it told 60,000 phones about a new schedule. The campaign stood at
**4,500 phones**, and two minutes later it still did. The second notifier was well, on another machine, and asked for
the turn to send every two seconds.

## Why

The turn is a lock in PostgreSQL that ends with the connection of whoever holds it. When a program dies, its system
closes the connection, and the other one takes over within seconds. The same drill had just shown that.

A machine without power closes nothing. To PostgreSQL the connection looked quiet, not dead, and Linux asks a quiet
connection for a sign of life after two hours.

## What has changed

- The database asks after 5 quiet seconds and gives up after two more tries, so a dead machine loses its turn after 15.
  That was only half of it, see [08](08-the-answer-that-nobody-took.md).
- The drill pulls the network cable of the machine before it switches it off. Killing a container alone still lets its
  system say goodbye, and hides exactly this.

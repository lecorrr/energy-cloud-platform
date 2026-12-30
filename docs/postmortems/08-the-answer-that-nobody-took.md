# 08 The answer that nobody took

Eleven drills in a row went well. In the twelfth the campaign stood at **6,840 of 60,000 phones** for a quarter of an
hour, and the picture was that of [01](01-the-turn-of-a-dead-sender.md): a machine was gone, and the dead notifier on
it still had the turn to send. But since then the database hung up after 15 quiet seconds.

## Why

This connection was not quiet. The database had just sent 500 phones to a machine that no longer existed. While an
answer is on its way, Linux does not ask for a sign of life. It sends the answer again, later each time, and gives up
after 15 minutes. What the first repair had set is only for connections on which nobody waits for anything.

The sender reads 500 phones every few seconds, and the machine has to die in just that moment. So the drill had been
lucky eleven times.

On the way we saw something else. After a machine had been away, both notifiers were on the other one, and stayed there.
The second one is there for the loss of a machine, and would have gone with the first.

## What has changed

- `tcp_user_timeout` ends a connection when something was sent and nobody has confirmed it for 15 seconds.
- The drill does not need bad luck any more. It lets the sender wait for an answer, pulls the cable, and only then does
  the database answer. With the old setting it failed at once. With the new one the campaign went on after 19 to 26
  seconds, in twelve drills out of twelve.
- The second notifier rather waits for another machine than start beside the first, and the drill checks that.

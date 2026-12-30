# 05 The instances that only said no

To see what the pace is good for, everybody was told at once. That it would not go well was the point. But two instances
that answer 1,400 requests a second when they are busy showed the schedule to about **20 people a second**.

## Why

Nearly 10,000 requests a second arrived, most of them for the second or third time. Each instance works on 100 at once
and refuses the next, which is quick, but not free: somebody has to take the request, look at it and answer "try again".
With thousands of them a second that was all that the instances did.

The people who were refused came back later and later, as they should. There were just always more of them.

It is not only about this experiment. When the power goes out in a whole district, nobody has sent a push, and everybody
opens the app in the same minute.

## What has changed

- The gateway opens 50 connections to each instance and keeps 100 requests waiting. Whatever comes on top is refused
  there, which costs almost nothing. In the next run it refused 325,893 times, and the instances never.
- The same two instances then served 400 to 800 people a second, and the third one was there when it was needed.
- An instance still refuses what is more than 100 at once, in case somebody comes past the gateway.

# Architecture

One idea carries the rest: **this platform causes its own rush hour, so it decides when that comes.** A new outage
schedule goes to every phone, and everybody who hears about it opens the app. So the number of phones to tell decides
how many instances of the API there should be, and the number of instances that really answer decides how fast the
phones are told. If the instances come late, telling everybody takes longer. Nothing breaks.

Six things must never happen, whatever breaks:

1. Somebody who was told about a schedule opens the app and sees an older one.
2. A meter reading that a customer has a confirmation for is lost, or counted twice.
3. A customer sees or changes anything of another.
4. Anybody but the grid operator decides what the customers are told.
5. A campaign stops halfway, and nobody goes on with it or hears of it.
6. Our own pushes push everybody else out of the app.

What it is built for:

| | |
|---|---|
| How much | 640,000 households. A new schedule reaches all of them in 20 minutes, which is 1,000 requests a second. The cluster on your computer has a tenth of the phones and a tenth of the time, so the load in a second is the same |
| How fast | 95 of 100 requests are answered within 100 ms while everybody is being told |
| How reliable | Whoever opens the app gets an answer, if need be because the app tries again by itself. An instance, a database or a whole machine may die meanwhile |
| After the loss of the primary database | No confirmed reading is lost. For 5 to 25 seconds nobody gets a new confirmation or sees the balance. The outages stay visible |

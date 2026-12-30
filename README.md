# energy-cloud-platform

The platform behind the app of Vohnyk, an invented company that sells electricity to 640,000 homes in Ukraine. The app
answers three questions: when will the power be off, what do I owe, and here is my meter reading.

When there is not enough power for everybody, the grid operator switches it off in turns, and announces every evening
who is off when. That goes to every phone at once, and then everybody opens the app. **So the platform causes its own
rush hour, and this is about deciding when it comes:** the number of phones to tell says how many instances there should
be, and the number of instances that really answer says how fast the phones are told.

[ARCHITECTURE.md](ARCHITECTURE.md) says what must never happen, whatever breaks. The rest follows.

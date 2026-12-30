# 07 The answers that needed no database

Every instance has the outages in memory, so that it can show them without the database. When the drill killed the
primary database, **more than half of the questions about the outages** were refused all the same, for two or three
seconds.

## Why

An instance works on 100 requests at once, whatever they are about. The database was gone without a word, so everybody
who asked for an account waited up to three seconds for it. With 90 of them a second for each instance the 100 places
were soon taken, and there was none left for those whose answer was ready.

The drill had shown it all the time and not said so. It counted the requests that had to be sent again, and not what
they were about.

## What has changed

- Requests that need the database get 60 of the 100 places. When these are taken, the next one is refused at once.
- The same once more, five instances with 900 requests a second: before, 474 and 815 questions about the outages were
  refused, and now none, three times in a row.
- The drill says how many of the requests it counts were about the outages.

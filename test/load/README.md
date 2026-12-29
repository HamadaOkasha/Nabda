# Load test

Checks the targets of section 3.6 of the specification on a database with 500 clinics and a year of invented appointments (about 1.2 million). It is run by hand, not in CI. Everything in the database is made up: never point it at another one. `seed.sql` refuses any database that is not called `NabdaLoad`.

1. Create the database `NabdaLoad` with the Migrator, and run a Release build of the API on it at `https://localhost:44344`. Raise `RateLimiting:Pages`, `Global` and `TokenAuth` with environment variables, because all requests come from one address, and set the log level to `Warning`.
2. Register one doctor, `Test-1234` as the password, with two branches, services and a schedule for every day (morning by time, evening by order), and approve it. Its data is the template of the other clinics.
3. `sqlcmd -d NabdaLoad -f 65001 -i seed.sql` (about 5 minutes, 1 GB of disk).
4. `node load.mjs 60 20` as a warm-up, then `node load.mjs 1000 60`: 1,000 people, 300 of them clinic staff, each with a pause of 5 seconds on average.
5. `top-queries.sql` shows which queries cost the database most.

6. `python other_clinic.py` signs in as one clinic and calls every API method that takes an ID with the IDs of another clinic (Swagger must be on, as in Development). It fails if any row of the other clinic changes. Read what it prints: each answer that succeeded must hold no data of a clinic.
7. `node rush.mjs 200` lets everyone press at the same moment: 200 bookings for one time at the reception and on the website, buttons pressed twice, a queue in which everything is pressed at once, and 25 clinics that send their offline work together, four times each. It fails if anything happens twice.

## Results

28 December 2026, on one developer machine that ran the API, LocalDB and the test itself:

| 95% of requests are faster than | Target | Before the fix | After it | With the security changes too |
|---|---|---|---|---|
| Reads, in the portal and on the public pages | 500 ms | 5,895 ms | 97 ms | 48 ms |
| Booking confirmation | 1,500 ms | 32,307 ms | 166 ms | 78 ms |

The first run, whose public pages also answered with errors because of wrong addresses in the script, showed that no query used the index on the clinic. `UseAbpQueryCompiler` fixed it. Repeat the test on the production server before launch: these figures do not tell how that server performs.

29 December 2026, with the functions of Release 2 in the test, on the same machine. **It ran on battery, at about 40% of its speed**, so compare these times only with each other:

| 1,000 people | Limit of 100 connections, just after a start | 400 connections, just after a start | The same with doctor cards kept for a minute | Once warm |
|---|---|---|---|---|
| Requests with an error | Nearly all | None | None | None |
| Doctor search, half of the requests | 66 s | 5.4 s | 0.2 s | 0.05 s |
| Booking, half / 95% | Over 60 s | 5.4 s / 11.4 s | 2.4 s / 6.7 s | 0.35 s / 1.2 s |
| All reads, 95% | 70 s | 5.9 s | Not noted | 0.85 s |

A request can need a second connection to the database while it holds one. With the usual 100 connections, 100 requests at once could each wait for another, and nothing moved any more. `ConnectionPool` now allows 400 unless the connection string says something else. A page of the doctor search ran about 80 queries, 8 for each doctor on it.

`rush.mjs` held in every run: one booking for 200 presses, at the reception and on the website, in at most 6 seconds. Afterwards the database had no time that was booked twice, no patient who arrived twice and no message that failed.

`DoubleBooking_Tests` checks in CI that 200 requests for one time give one booking.

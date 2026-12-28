# Load test

Checks the targets of section 3.6 of the specification on a database with 500 clinics and a year of invented appointments (about 1.2 million). It is run by hand, not in CI. Everything in the database is made up: never point it at another one. `seed.sql` refuses any database that is not called `NabdaLoad`.

1. Create the database `NabdaLoad` with the Migrator, and run a Release build of the API on it at `https://localhost:44344`. Raise `RateLimiting:Pages`, `Global` and `TokenAuth` with environment variables, because all requests come from one address, and set the log level to `Warning`.
2. Register one doctor, `Test-1234` as the password, with two branches, services and a schedule for every day (morning by time, evening by order), and approve it. Its data is the template of the other clinics.
3. `sqlcmd -d NabdaLoad -f 65001 -i seed.sql` (about 5 minutes, 1 GB of disk).
4. `node load.mjs 60 20` as a warm-up, then `node load.mjs 1000 60`: 1,000 people, 300 of them clinic staff, each with a pause of 5 seconds on average.
5. `top-queries.sql` shows which queries cost the database most.

6. `python other_clinic.py` signs in as one clinic and calls every API method that takes an ID with the IDs of another clinic (Swagger must be on, as in Development). It fails if any row of the other clinic changes. Read what it prints: each answer that succeeded must hold no data of a clinic.

## Results

28 December 2026, on one developer machine that ran the API, LocalDB and the test itself:

| 95% of requests are faster than | Target | Before the fix | After it | With the security changes too |
|---|---|---|---|---|
| Reads, in the portal and on the public pages | 500 ms | 5,895 ms | 97 ms | 48 ms |
| Booking confirmation | 1,500 ms | 32,307 ms | 166 ms | 78 ms |

The first run, whose public pages also answered with errors because of wrong addresses in the script, showed that no query used the index on the clinic. `UseAbpQueryCompiler` fixed it. Repeat the test on the production server before launch: these figures do not tell how that server performs.

That 200 requests for one time give one booking is tested by `DoubleBooking_Tests`.

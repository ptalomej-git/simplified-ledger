# Simplified Ledger

A single EUR ledger. Money can be reserved (suspense), released (unwind) or spent (commit).
ASP.NET Core on .NET 10, PostgreSQL and Next.js; everything runs in Docker.

## Run

```
docker compose up --build -d
```

- Web application: http://localhost:3000
- API: http://localhost:8080

`docker compose down` keeps the data. For a clean ledger with €1,000.00:

```
docker compose down -v
docker compose up --build -d
```

Operation log: `docker compose logs api`

## Test

```
docker compose -f docker-compose.tests.yml run --build --rm tests
docker compose -f docker-compose.tests.yml down -v
```

The TRX report is written to `TestResults/ledger-tests.trx`. The tests use their own containers and databases and
never touch the application's ledger. Only Docker is needed.

The load test (NFR-02) prints its timings and random seed into the report; set `LOAD_SEED` to repeat the same data.

An optional test measures the API with 1,000,000 recorded transactions. It overwrites the report, so run it separately:

```
docker compose -f docker-compose.tests.yml run --build --rm tests --filter Category=Million --logger "console;verbosity=detailed"
```

## Structure

```
backend/
  Ledger.slnx
  src/Host/               starts the application: logging, error handling
  src/Modules/Ledger/
    Domain/               reference rules, statuses
    Features/             one folder per operation: command or query, handler, endpoint
    Infrastructure/       connection pool, locking transaction, database scripts
    Cqrs/                 handler interfaces, command result, operation log
    LedgerModule.cs       the only public type
  tests/Ledger.Tests/
frontend/                 Next.js page
```

## Design decisions

- **A module, ready for a modular monolith.** `Ledger` is the module and `Host` the application that runs it. The module
  exposes one public type with two methods, `AddLedgerModule` and `MapLedgerModule`; a test guards that boundary. It owns
  its connection pool and the database schema `ledger`. Other modules would need a public contracts project, and
  integration events with an outbox; neither is here, because nothing would use them yet.
- **CQRS, one folder per use case.** `Features/` holds three commands (`CreateSuspense`, `CommitSuspense`,
  `UnwindSuspense`) and two queries (`GetLedger`, `ListSuspenses`), each with its handler and endpoint. Commands run in a
  `LedgerTransaction`; queries only read and take no lock. Both sides share one database: separate stores would add
  eventual consistency that a ledger page does not need.
- **Own CQRS interfaces, for this size only.** Two small interfaces and a logging decorator cover five use cases without a
  dependency. In a real project I would use a library the team already knows, such as MediatR or Mediator: it registers
  handlers automatically and has a ready pipeline for logging and validation. MediatR 13 and later needs a license
  (free for small companies). The handlers would stay almost the same, and the decorator would become a pipeline behavior.
- **One lock for all writes.** Each operation is one database transaction that first locks the single `ledger` row.
  Writes run one after another, so the checks after the lock cannot be invalidated by a competing request.
  Success is reported only after `COMMIT`. Database constraints are a second barrier against negative balances.
- **Idempotency by reference.** A replay is looked up under the same lock, before the funds check.
- **Versioned database scripts (DbUp).** The first version of the database is `Migrations/0001_initial_schema.sql`. Scripts
  not yet listed in `ledger.schema_versions` run at startup, in one transaction and under a lock. A schema change is a new
  numbered script; a released one is never edited.
- **`bigint` cents** in the database, as in the API: no conversion and no rounding.
- **Available is computed**, never stored, so it cannot disagree with the other two balances.
- **Explicit SQL (Dapper)** instead of an ORM: locking is the core of the solution and should be visible.
- **The browser calls the API through the Next.js server**, so the API needs no CORS.
- **HOT updates on `ledger`.** Every write updates its only row, so the table has `fillfactor = 50` and no index on the
  balances. Measured with 6,000 updates from 10 clients, 99.3% are HOT with `fillfactor` 100, 50 and 10 alike:
  with one row, the setting documents the intent rather than adding speed.
- **No separate journal table.** A suspense has at most two events, and its row records both.

### Pagination (an addition to the contract)

`GET /api/suspenses` without parameters returns everything, as the contract says. Clients may opt in to pages:

- `limit`: 1 to `Pagination:MaxPageSize` (default 1000, environment variable `Pagination__MaxPageSize`);
  0 or no value means no limit.
- `after`: reference of the last transaction already received.
- A `Link: <...>; rel="next"` header is present when there are more transactions. The newest come first.

### Interpretations of the specification

- A reference has 1 to 64 characters: Latin letters, digits, `-`, `_`, `.`, `~`; it is case-sensitive.
  `.` and `..` alone are refused, because URL normalization would make them unreachable.
- An `amountMinor` above the available balance is 409; one that does not fit a 64-bit integer is 400.
- In the web form both `0.50` and `0,50` are accepted. `1,000` is refused as ambiguous.

## Known limitations

- Writes do not run in parallel. This is intended for one ledger; throughput is bounded by the disk's commit speed.
- The full list is streamed, so it does not exhaust the API's memory, but it is heavy for clients on very large data.
- There is no authentication, as specified, and the database password is a local default. Do not expose this setup.
- The web interface was checked by hand; there is no automated browser test.

## Requirements

Tests are in `backend/tests/Ledger.Tests`, the ledger module in `backend/src/Modules/Ledger`, the page in `frontend/app`.

| Requirement | Implementation | Verification |
|---|---|---|
| BR-01, BR-02, BR-03 | `CreateSuspense`, `CommitSuspense`, `UnwindSuspense` | `OperationTests` |
| BR-04 | `suspenses` table, `ListSuspenses` | `OperationTests`, `PaginationTests` |
| BR-05 | `Reference`, `CreateSuspense`, `0001_initial_schema.sql` | `ValidationTests` |
| BR-06 | Funds check under the lock, `CHECK` constraints | `OperationTests`, `ConcurrencyTests` |
| BR-07, BR-08 | `CreateSuspense`, `SuspenseClosing`, `UNIQUE (reference)` | `OperationTests` |
| BR-09 | `LedgerTransaction`: `SELECT ... FOR UPDATE` on `ledger` | `ConcurrencyTests` |
| BR-10 | Database transactions, `ledger-data` volume | `DurabilityTests`; by hand: `down` and `up` |
| NFR-01 | PostgreSQL write-ahead log, reply after `COMMIT` | By hand: database process and containers killed during writes, every acknowledged operation present afterwards |
| NFR-02 | | `LoadTests`: API and database limited to 1 CPU and 512 MB each |
| NFR-03 | Command handlers, `Error`, exception handler in `Program.cs` | `ValidationTests`, `DurabilityTests`; by hand: database stopped |
| NFR-04 | `LoggingCommandHandler` | By hand: `docker compose logs api` |
| FR-01 to FR-05 | `frontend/app/page.tsx` | By hand in a browser |
| Contract (section 7) | `Features`, `Contracts.cs` | `OperationTests`, `ValidationTests` |

# Student Fee & Due Ledger

[![CI](https://github.com/raihannishat/student-fee-ledger/actions/workflows/ci.yml/badge.svg)](https://github.com/raihannishat/student-fee-ledger/actions/workflows/ci.yml)

Fee and due ledger for a multi-branch IT training institute. Admissions with course-wise fees and a discount,
counter payments with gapless per-branch receipt numbers, reversals instead of deletes, and a daily collection
report per branch for cash reconciliation.

| Part | Stack |
| --- | --- |
| `backend/` | ASP.NET Core 8 Web API, EF Core 8 + PostgreSQL 16, Redis 7 |
| `frontend/` | React 18 + TypeScript, Vite, TanStack Query; types generated from the OpenAPI document |
| `loadtest/` | k6 script and a SQL check for the ledger invariants |
| `.github/` | CI (build, analyzers, tests, e2e on the real stack, vulnerability checks) and Dependabot |

Design choices and trade-offs are in [DECISIONS.md](DECISIONS.md). How AI tools were used is in
[AI_USAGE.md](AI_USAGE.md).

**What is enforced, and how it is proven**

| Rule from the brief | Enforced by | Proven by |
| --- | --- | --- |
| No over-payment, even with many cashiers at once | Student row lock (`FOR UPDATE`) + `CHECK (total_paid <= total_payable)` | 50 parallel payments from 2 API instances; load test + `verify.sql` |
| Receipt numbers gapless and unique per branch, also when payments fail | Branch counter row incremented in the payment's transaction + `UNIQUE (receipt_no)` | 200 parallel payments with failures mixed in; receipt audit page; load test |
| Payments are never edited or deleted; one reversal per payment | DB triggers block `UPDATE`/`DELETE`/`TRUNCATE`; `UNIQUE (payment_id)` on reversals | Direct-SQL tests; 20 parallel reversals → one 201, nineteen 409 |
| Later fee changes don't touch enrolled students | Fee snapshot per student course | Integration test |
| Half-up rounding of the discount | `FeeCalculator` | Unit tests + property tests (5,000 random cases vs exact integer maths) |
| Days are Bangladesh days, reports never change afterwards | `business_date` (Asia/Dhaka) stored per row; reversals count on their own day | Test that moves the clock past Dhaka midnight; tests run with the server in New York time |
| Double clicks never pay or reverse twice | `Idempotency-Key` (unique in DB) + synchronous UI guard | Concurrency test (10 requests, 1 key); Playwright double-click |
| Several app instances | All locks in PostgreSQL; advisory lock for migrations | Every concurrency test runs on two API instances |

## Screenshots

| Students | Student details |
| --- | --- |
| ![Students list with payable, paid and due](docs/screenshots/1-students.jpg) | ![Student details with course-wise fees, payments and a take-payment form](docs/screenshots/2-student-details.jpg) |
| **Admission** (live preview, 1,312.5 rounds half up to 1,313) | **Reverse a payment** (reason required) |
| ![Admission form with fee preview](docs/screenshots/4-admission.jpg) | ![Reverse payment dialog](docs/screenshots/3-reverse-dialog.jpg) |
| **Daily collection** (Bangladesh day, reversals on their own day) | **Due report** (bonus, by program) |
| ![Daily collection report for a branch](docs/screenshots/5-daily-collection.jpg) | ![Branch due report by program](docs/screenshots/6-due-report.jpg) |
| **Printable receipt** | **Receipt audit** (gaps would show here) |
| ![Printable money receipt](docs/screenshots/9-receipt.jpg) | ![Receipt audit across branches](docs/screenshots/10-receipt-audit.jpg) |
| **Setup** (branches, programs, course fees) | **API reference** (Scalar) |
| ![Setup page](docs/screenshots/7-setup.jpg) | ![Scalar API reference](docs/screenshots/8-api-docs-scalar.jpg) |

## How it works

```mermaid
flowchart LR
    UI["React UI<br/>(nginx, non-root)"] -- "JSON + Idempotency-Key" --> API1["API instance 1"]
    UI --> API2["API instance N"]
    API1 & API2 -- "transactions, row locks,<br/>advisory locks" --> PG[("PostgreSQL<br/>source of truth")]
    API1 & API2 -. "cache only:<br/>branches, programs, closed days" .-> R[("Redis")]
```

Taking a payment is one database transaction. Locks are always taken in the same order (student, then the branch's
receipt counter), so two cashiers never deadlock, and the counter is only touched after every check has passed:

```mermaid
sequenceDiagram
    autonumber
    participant C as Cashier UI
    participant A as API
    participant D as PostgreSQL
    C->>A: POST /students/{id}/payments (Idempotency-Key)
    A->>D: key already used? → return the first result (200)
    A->>D: BEGIN
    A->>D: SELECT … FROM students WHERE id = @id FOR UPDATE
    Note over A,D: other payments/reversals for this student wait here
    A->>A: amount ≤ due? receivedAt today (Dhaka) and not in the future?
    alt invalid or above due
        A->>D: ROLLBACK (no receipt number used)
        A-->>C: 400 / 422 with a readable message
    else ok
        A->>D: UPDATE branch_receipt_counters SET last_sequence = last_sequence + 1 RETURNING …
        A->>D: INSERT payment (receipt BBB + 7-digit sequence), total_paid += amount
        A->>D: COMMIT (any failure rolls the number back too)
        A-->>C: 201 with receipt number and new due
    end
```

## Run everything with Docker

Requires Docker Desktop (or Docker Engine with Compose v2).

```bash
docker compose up --build
```

| What | URL |
| --- | --- |
| App (UI) | http://localhost:5173 |
| API | http://localhost:8080 |
| API reference (Scalar) | http://localhost:8080/scalar/v1 |
| Health | http://localhost:8080/health/live, http://localhost:8080/health/ready |

The database schema is created and migrated automatically when the API starts.

- **Sample data:** `SEED_DEMO_DATA=true docker compose up --build` (PowerShell: `$env:SEED_DEMO_DATA="true"; docker compose up --build`)
  fills an empty database with two branches, two programs, five students and some payments.
- **Start from an empty database:** `docker compose down -v`.
- **Passwords and settings** have development defaults in `docker-compose.yml`. To change them, copy `.env.example`
  to `.env`. If you change database passwords after the first start, run `docker compose down -v` once.

**First steps in the UI:** open *Setup*, create a branch and a program with courses, pick your branch in the
dropdown at the top, then go to *Admission*.

## Run without Docker (development)

Requirements: .NET 8 SDK or newer, Node.js 20+, PostgreSQL and Redis. The databases can still come from Docker:

```bash
docker compose up -d postgres redis
```

Backend (listens on http://localhost:8080):

```bash
cd backend
dotnet run --project src/FeeLedger.Api
```

Frontend (http://localhost:5173):

```bash
cd frontend
cp .env.example .env      # optional: change VITE_API_BASE_URL
npm install
npm run dev
```

### Configuration

Backend, via environment variables:

| Variable | Default |
| --- | --- |
| `ConnectionStrings__Postgres` | `Host=localhost;Port=5432;Database=feeledger;Username=feeledger_app;Password=feeledger-app-dev` |
| `ConnectionStrings__Redis` | `localhost:6379,password=redis-dev,abortConnect=false` |
| `Redis__KeyPrefix` | empty (set it when several deployments share one Redis) |
| `Cors__Origins` | `http://localhost:5173,http://127.0.0.1:5173` (comma-separated, or `*`) |
| `RateLimiting__WritesPerMinute` | `1200` per client IP for POST/PATCH; `0` turns it off |
| `Seed__DemoData` | `false` |
| `ASPNETCORE_URLS` | `http://localhost:8080` in development, `http://+:8080` in Docker |

Frontend:

| Variable | Where | Default |
| --- | --- | --- |
| `VITE_API_BASE_URL` | `frontend/.env` when running `npm run dev` / `npm run build` | `http://localhost:8080` |
| `API_BASE_URL` | frontend container at runtime (written to `/config.js` and the CSP on start) | `http://localhost:8080` |

If you change the frontend URL or port, add it to `Cors__Origins` as well.

## Security

- **Ledger integrity in the database:** triggers make `payments` and `payment_reversals` append-only; check and
  unique constraints back every money rule, so a bug or a manual SQL session cannot break them.
- **Least privilege:** the API connects as `feeledger_app`, which owns only its database (not a superuser).
  Containers run as non-root users, with `no-new-privileges` and all Linux capabilities dropped; the API container
  has a read-only file system. PostgreSQL and Redis ports are bound to `127.0.0.1`, and Redis needs a password.
- **HTTP hardening:** a strict Content-Security-Policy on the UI (scripts only from itself, API calls only to the
  configured API), `X-Frame-Options: DENY`, `nosniff`, `Referrer-Policy`, and a CSP on the API too.
- **Abuse protection:** write endpoints are rate-limited per client IP (429 with a problem-details body).
- **Input:** every field is validated server-side with readable messages; amounts are whole taka; request ids
  from clients are accepted only if they are short and safe.
- **Supply chain:** CI fails on known-vulnerable NuGet or npm packages; Dependabot keeps them current.
- **Not included, on purpose:** login. The brief says no login is needed; DECISIONS.md lists it first among the
  changes for production.

## Observability

Every request gets an `X-Request-Id` (the caller's, if safe, otherwise a new UUIDv7). It is returned in the
response header and in every error body, and the UI shows it as a "Reference" on server errors. Outside development
the API logs JSON lines that include the request id, so one cashier's error can be found in the logs at once.

## Tests

| Suite | What | Run |
| --- | --- | --- |
| Backend unit | Fee maths, rounding (+ property-based tests with FsCheck), Dhaka days, receipt format, UUIDv7, time parsing | `cd backend && dotnet test` |
| Backend integration | Real PostgreSQL + Redis (Testcontainers): every rule above, concurrency on two API instances, DB immutability, audit, cache, rate limiting, security headers, demo seed | same command |
| Frontend unit | Time-zone handling, money parsing, API errors, CSV export, UUIDv7 | `cd frontend && npm test` |
| End-to-end | Playwright on the running stack: full cashier flow with double clicks, browser in another time zone, error messages, accessibility (axe, WCAG 2 AA), keyboard navigation | `cd frontend && npx playwright install chromium && npm run e2e` |

The integration tests need Docker running (Testcontainers). To use servers you already have instead:

```bash
# PowerShell: $env:FEELEDGER_TEST_POSTGRES="Host=localhost;Username=postgres;Password=postgres-admin-dev;Database=postgres"
export FEELEDGER_TEST_POSTGRES="Host=localhost;Username=postgres;Password=postgres-admin-dev;Database=postgres"
export FEELEDGER_TEST_REDIS="localhost:6379,password=redis-dev"
dotnet test
```

Each test class gets its own fresh database and its own Redis key namespace.

**Code quality gates** (all run in CI): .NET analyzers with warnings as errors, `dotnet format`, ESLint, Prettier,
TypeScript strict mode, and a check that `frontend/src/api/schema.ts` matches the API's OpenAPI document
(regenerate with `npm run api:types` while the API is running).

## Load test (bonus)

[k6](https://grafana.com/docs/k6/latest/set-up/install-k6/) script in `loadtest/payments.js`. It creates branches, a
program and students, then many virtual cashiers take payments at random branches at the same time.
k6 sends everything from one IP, so start the API with the rate limit off (`RateLimiting__WritesPerMinute=0`).

```bash
k6 run -e STUDENTS=4000 -e VUS=50 -e DURATION=45s loadtest/payments.js
# then check the ledger: every query must return 0 rows
psql "host=localhost user=feeledger_app password=feeledger-app-dev dbname=feeledger" -f loadtest/verify.sql
```

Result on a 2 vCPU Linux VM with the API (Release build), PostgreSQL, Redis and k6 all on the same machine:

| Metric | Value |
| --- | --- |
| Virtual cashiers | 50, for 45 s, 2 branches, 4,000 students |
| Payment requests | 20,623 (19,771 created, 852 rejected as more than due) |
| Throughput | ~288 payments created per second (~17,000 per minute) |
| Latency, take payment | p50 48 ms, p95 421 ms, p99 736 ms |
| Failed requests | 0 |
| `verify.sql` | 0 rows: receipts 1-9,901 and 1-9,870 with no gaps or duplicates; no over-payment |

A 60 s run with only 300 students (dues run out fast, so most requests are 422) handled ~617 requests/s with
p95 117 ms. The brief expects hundreds of payments per minute in admission season; one small server handles about
17,000.

## API

Full reference with try-it-out at http://localhost:8080/scalar/v1. Summary:

| # | Endpoint | Notes |
| --- | --- | --- |
| 1 | `POST /branches` | `{ name }`; code (101-999) is assigned automatically |
| 2 | `GET /branches` | |
| 3 | `POST /programs` | `{ name, courses: [{ name, fee }] }` |
| 4 | `GET /programs` | with courses and current fees |
| 5 | `PATCH /courses/{courseId}` | `{ fee }`; affects future admissions only |
| 6 | `POST /students` | `{ name, mobile, branchId, programId, courseIds, discountPercent }` |
| 7 | `GET /students?search=&page=&pageSize=` | search by name or mobile |
| 8 | `GET /students/{studentId}` | course-wise fees, totals, payments and reversals |
| 9 | `POST /students/{studentId}/payments` | `{ branchId, amount, receivedAt? }`, optional `Idempotency-Key` header; 422 above due |
| 10 | `POST /payments/{paymentId}/reversal` | `{ reason, branchId? }`, optional `Idempotency-Key`; 409 if already reversed |
| 11 | `GET /branches/{branchId}/collections?date=YYYY-MM-DD` | daily collection in Bangladesh time |
| bonus | `GET /branches/{branchId}/dues` | due of the branch's students, by program |
| extra | `GET /payments/{paymentId}` | everything a printed receipt needs |
| extra | `GET /receipts/audit` | per branch: receipts 1..N all present exactly once, missing numbers if any |
| extra | `GET /health/live`, `GET /health/ready` | liveness; readiness (database reachable) |

Money is in whole taka. Times are ISO 8601; a `receivedAt` without an offset is read as Bangladesh time. Ids are
UUIDv7. Errors are RFC 7807 problem details with a stable `code` (e.g. `AMOUNT_EXCEEDS_DUE`, `ALREADY_REVERSED`,
`VALIDATION_FAILED`, `RATE_LIMITED`), per-field `errors` and the `requestId`.

# Decisions

What I assumed where the brief is silent, the trade-offs I took, and what I would change for production.

## Core design

### PostgreSQL is the only source of truth; every guarantee lives in one transaction

All rules about money (no over-payment, gapless receipts, one reversal per payment) are enforced inside a database
transaction, never in application memory or Redis. That is what makes them hold with several API instances: there is
no state in the app servers to get out of sync.

A payment runs as one transaction:

1. `SELECT … FROM students WHERE id = @id FOR UPDATE` locks the student. Every payment and reversal for that student
   queues here, across all instances.
2. Validate: amount > 0, `receivedAt` not in the future and on today's date, amount ≤ due (otherwise **422**).
3. `UPDATE branch_receipt_counters SET last_sequence = last_sequence + 1 … RETURNING last_sequence` gives the
   receipt number.
4. Insert the payment, add the amount to `students.total_paid`, commit.

The lock order is always student, then branch counter, so payments cannot deadlock. A reversal locks the same student
row, so payments and reversals for one student are serialized too.

**Defence in depth:** even if the application logic were wrong, the database rejects the result.

- `CHECK (total_paid BETWEEN 0 AND total_payable)` stops over-payment.
- `UNIQUE (receipt_no)` stops duplicate receipts.
- `UNIQUE (payment_id)` on reversals stops a second reversal.

### Gapless receipt numbers: a counter row, not a sequence

PostgreSQL sequences are not transactional. A rolled-back insert burns its number, which would leave exactly the gaps
the audit treats as theft. Instead each branch has one counter row, incremented in the same transaction as the
payment insert. If anything fails after the increment, the rollback returns the number too.

The counter is incremented *after* all validation. A payment rejected for being over the due never touches the
counter or waits on its lock.

**Trade-off:** all payments of one branch serialize on that branch's counter row, but only for the last few
milliseconds of their transaction. The load test (2 branches, 50 concurrent cashiers) sustained ~288 payments/s, far
above "hundreds per minute". If one branch ever needed more, the fix is per-counter (per-cashier-desk) receipt series.
That would change the receipt format, so I did not do it speculatively.

**Format:** `BBB` + `SSSSSSS` = 10 digits. The first three digits are the branch code, assigned automatically from
101 to 999, so it never starts with 0 and is always 3 digits. The last seven are the branch's sequence (up to
9,999,999). Example: branch 101's first receipt is `1010000001`. Exhausting either range is a clear 422 error, not
silent overflow.

**Reversals do not take a receipt number.** A reversal points at the original receipt. The reversed receipt keeps its
number, and the counter never goes back, so a reversed number is never reused.

### Fee snapshot at admission

`student_courses` stores each course's fee *as it was at admission*. `students` stores `total_fee`,
`total_discount` and `total_payable`, computed once. `PATCH /courses/{id}` only changes `courses.fee`, which is
read only by new admissions. Nothing about an enrolled student is ever recalculated.

### Rounding

The discount is `round_half_up(total_fee × percent / 100)`, computed once on the total, not per course, in
`decimal`. All values are non-negative, so `MidpointRounding.AwayFromZero` is half-up. Example: 87.5 → 88. The
percent must be 0-100 with at most 2 decimals, otherwise 400 (12.345 is rejected, not rounded). The UI preview uses
the same rule, but the server's number is the one saved.

### Denormalized `total_paid`

The student list must show the due for every student, and the due report sums across a branch. Summing payments
minus reversals for each row would get slower as the ledger grows. `total_paid` is updated only while the student row
is locked, in the same transaction as the payment or reversal, so it cannot drift. The integration tests and
`loadtest/verify.sql` check after every concurrency scenario that it equals the ledger sum.

### Days are Bangladesh days, stored with the row

Every payment and reversal stores a `business_date`, the Asia/Dhaka date, computed when it is written. Reports filter
on that column with an index. The server's own time zone never matters. If the OS has no tzdata, the code falls back
to a fixed UTC+6 zone, which is exact because Bangladesh has no DST.

- A payment counts on the Dhaka date of its `receivedAt`.
- A reversal counts on the Dhaka date when it was made, at the **original payment's branch**, as the brief says.
  The branch selected in the UI when reversing is stored separately, only for audit (`requested_at_branch_id`).

### Idempotency for double clicks and retries

The UI makes a key (UUID) per intended operation and sends it as the `Idempotency-Key` header.

- The key is a unique column on `payments` and `payment_reversals`, in the same transaction as the money movement.
  It is not in Redis, so it cannot be lost or expire while it still matters.
- Same key again: the first result comes back with 200 instead of 201.
- Same key with a different body: 422 `IDEMPOTENCY_KEY_REUSED`.
- Two requests with the same key racing: one wins, the other hits the unique index, and its transaction (including
  its receipt number) rolls back. It then returns the winner's result.
- The header is optional for API clients. Without it, every request is a new operation.

The UI also has a synchronous guard. A fast double click does not even send a second request, and the button is
disabled while a request is in flight. The key is renewed after a success or a 4xx, or when the user edits the
amount or time. It is kept after a network error or a 5xx, so pressing the button again cannot pay twice.

### Several instances

The app keeps no in-memory state that needs to be consistent. Migrations run on startup under a PostgreSQL advisory
lock, so instances starting together migrate once. Branch codes are allocated under another advisory lock. The
concurrency tests run two separate API instances against one database.

### The ledger is append-only in the database, not only in code

A migration adds triggers that raise an error on any `UPDATE`, `DELETE` or `TRUNCATE` of `payments` and
`payment_reversals`. "A payment cannot be deleted or changed, only reversed" then holds even against a bug, a script
or someone in `psql`. The integration tests run exactly those statements and expect them to fail. The trade-off:
fixing bad data needs a deliberate migration that drops the trigger, which is the right amount of friction for money.

### Receipt audit as a feature

`GET /receipts/audit` (and the *Receipt audit* page) does what an auditor would: for each branch it checks that
receipts 1..N all exist exactly once, where N is the branch counter, and lists any missing numbers. A test simulates
the fraud the brief describes (a number handed out with no payment recorded) and the audit reports exactly that
number.

### Security and operations

- Least privilege everywhere: the API's database role owns only its database and is not a superuser; containers run
  as non-root with all capabilities dropped and `no-new-privileges`; the API's file system is read-only; database
  and Redis ports are bound to localhost; Redis needs a password.
- Browser hardening: a strict CSP on the UI (`script-src 'self'`, `connect-src` limited to the configured API,
  `frame-ancestors 'none'`), plus `nosniff`, `X-Frame-Options` and `Referrer-Policy`, on the API as well. Headers are
  added when the response starts, so error responses (where the exception handler clears headers) keep them too.
- Rate limiting applies to writes only, per client IP, with a generous default (1,200/minute). Several counters of
  one branch can share an office IP in admission season, so a tight limit would hurt real cashiers more than an
  attacker. It is configurable and can be turned off for load tests.
- Every request has an id (UUIDv7 unless the client sends a safe one) in the response, in error bodies and in every
  JSON log line, so "it failed, reference X" leads straight to the log.
- Health: `/health/live` (process up) and `/health/ready` (database reachable). Docker uses the API's own
  `--healthcheck` mode, so the image needs no curl.
- Secrets: compose has development defaults and reads overrides from `.env`; real deployments should inject them
  from a secret store.

### How the work is tested

- Rules that are easy to get subtly wrong (rounding, day boundaries, receipt format, UUIDv7) have property-based
  tests: thousands of generated inputs checked against an exact reference, not a few hand-picked examples.
- Every concurrency rule is tested against real PostgreSQL with two API instances. As a check on the tests
  themselves, removing the `FOR UPDATE` lock makes four of them fail.
- Playwright runs the real cashier flow on the running stack (double clicks, a browser in New York time, error
  messages), and axe checks WCAG 2 AA on every page. axe found two colour-contrast problems, which were fixed.
- The frontend's API types are generated from the OpenAPI document, and CI fails if they are out of date. Turning
  this on found that five endpoints had lost their success schema in the docs.

### Identifiers: UUID version 7

Every id (branch, program, course, student, payment, reversal) and every idempotency key the UI sends is a
UUIDv7 (RFC 9562). Its first 48 bits are the creation time in milliseconds. IDs created later sort later, so new
rows go at the end of the primary-key index instead of random pages like UUIDv4, and an id also shows roughly when
it was created. .NET 8 has no built-in generator (`Guid.CreateVersion7` arrived in .NET 9), so `Domain/Uuid7.cs`
implements it in a few lines. Unit tests check the version and variant bits, the timestamp and the sort order.
Ids are not used for business ordering: receipts have their own gapless numbers, and lists sort by explicit columns.

## Assumptions where the brief is silent

| Question | Decision | Why |
| --- | --- | --- |
| How far back can `receivedAt` be? | **Only earlier today** (Bangladesh time), not before the student's admission, not in the future (1 minute of clock-skew tolerance) | Back-dating into a closed day would change a report the branch has already reconciled. It also makes closed-day reports safely cacheable. |
| Who assigns branch codes? | The system: 101, 102, … | Always 3 digits and never ambiguous; no admin typo can collide. |
| Same mobile number admitted twice | Allowed in different programs (a new admission record); same program → 409 | A returning student takes a new batch; a double click on Save does not create a duplicate admission. |
| Mobile format | Bangladeshi mobile, normalized to `01XXXXXXXXX`; accepts spaces, dashes, `+880` | Makes search by mobile reliable. |
| Change courses or discount after admission | Not supported | Not asked for; the figures stay fixed once enrolled. |
| Can a student pay at a branch other than where they were admitted? | Yes. The payment uses the paying branch's receipt series and appears in that branch's collection | The brief says "any branch's counter". |
| Partial reversal | Not supported; a reversal reverses the whole payment, then a correct payment is taken | Simpler audit trail: one receipt, one amount. |
| 100% discount | Payable 0; any payment gets 422 | Falls out of the rules. |
| Deleting branches, programs, courses | Not supported | Admissions and payments refer to them. |
| Who is the cashier? | Not recorded (no login, per the brief) | First thing to add for production, see below. |
| Branch "due report" scope | Students admitted at the branch, whatever branch they paid at | Dues belong to where the student enrolled. |
| Paging | `GET /students` is paged (`page`, `pageSize` ≤ 200) | "All students" can be large; the UI pages through them. |

## Redis: what is in it and why

Redis is only a read-through cache. Every cache read and write is wrapped, so if Redis is down the API logs a warning
and reads from PostgreSQL (there is a test for this). No rule depends on Redis.

| Cached | TTL | Invalidated |
| --- | --- | --- |
| Branch list (every page load: the header dropdown) | 10 min | on branch create |
| Programs with courses and fees (admission screen) | 10 min | on program create and fee change |
| Collection report of a **closed** day | 7 days | never needed |

**Why closed-day reports are safe to cache:** payments must be dated today, and reversals count on the day they are
made, so a day's report cannot change once the day is over. "Closed" means 5 minutes after Dhaka midnight. The grace
period covers a transaction that started just before midnight and commits just after.

**Not cached:** today's report, student balances and the due report. They change with every payment, and a cashier
must never see a stale due.

**Not used for locks:** a Redis lock (Redlock) can be lost on lease expiry or failover. A row lock is part of the
same transaction that writes the money, which is both simpler and safer.

**Known trade-off:** cache-aside has a small window where a request that read the database just before an update
writes the old list back after the invalidation. This is bounded by the 10 minute TTL, and it only affects what is
*displayed*. Admission always reads fees from the database, never from the cache.

## UI

- The UI is in English. Money as `Tk 12,750`; times as `07 Dec 2026, 10:42 am`, always
  formatted with `timeZone: 'Asia/Dhaka'`.
- The "time received" input is read as Dhaka wall-clock time and sent with `+06:00`, so a cashier PC set to another
  zone still records the right moment.
- Errors: the API returns a readable `title` and a stable `code`. Field errors appear under their inputs. A network
  failure shows "Cannot reach the server…" with a *Try again* button. An error boundary replaces a crashed page with a
  message instead of a blank screen.
- The selected branch is remembered in `localStorage` (wrapped in try/catch for browsers that block storage).
- The UI checks the amount against the due before sending (instant feedback), but the server's 422 is what counts
  under concurrency.

## What I would change for production

1. **Authentication and roles:** cashier and admin. Record who took and who reversed each payment. Reversals over
   some amount, or of another branch's payment, would need a supervisor.
2. **Day close:** an explicit "close day" per branch with the counted cash. It would lock the day and store the
   reconciled totals with the difference, instead of relying on the today-only rule.
3. **Receipts:** a PDF receipt and an SMS to the student, in addition to the printable page.
4. **Outbox events:** `PaymentReceived` and `PaymentReversed` written to an outbox table in the same transaction, and
   published to a broker for accounting or SMS without risking the ledger.
5. **Metrics and tracing:** OpenTelemetry (lock wait time, 422 rate, receipts per minute per branch) on top of the
   request ids and JSON logs that exist now.
6. **Hot branch scaling:** if one branch ever outgrew a single counter row, use separate receipt series per counter
   desk.
7. **Operations:** run migrations as a separate deploy step rather than on startup; use a read replica for reports;
   PgBouncer; secrets from a secret store; TLS in front of both services.
8. **Data:** keep a fee history table (who changed what, when), and archive old ledger partitions by year.

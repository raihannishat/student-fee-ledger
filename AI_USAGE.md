# AI usage

## Tools

- **Claude (Anthropic)**, used as a pair programmer through the whole assignment: reading the brief, planning,
  writing most of the backend and frontend code, the tests, the load test and the first drafts of these documents.

## How I used it

1. **Plan first.** Before any code, I had it write a plan covering schema, how each rule would be enforced, the API,
   the test plan and a day-by-day schedule. I made these decisions on the plan:
   - the UI is in English;
   - `receivedAt` may only be earlier today, so closed days never change (see DECISIONS.md);
   - API docs are served with Scalar instead of Swagger UI;
   - the work is committed in small steps, by me;
   - UUIDv7 for every ID (time-ordered, so inserts stay index-friendly);
   - a further pass on standard practice and security: security headers, rate limiting, request ids, health
     checks, non-root containers and a least-privilege database user.
2. **Build in steps, each verified** against a real PostgreSQL 16 and Redis before moving on: setup API, then the
   ledger (admissions, payments, reversals, reports), the UI, then cache, bonus and load test.
3. **Verify the tests themselves.** After the concurrency tests passed on the first run, I temporarily removed the
   `FOR UPDATE` row lock. Four of the six concurrency tests then failed, which showed they really detect a race and
   were not passing by luck. The lock was put back.
4. **Check the UI in a real browser.** The whole flow was clicked through with Playwright, with the browser set to
   the New York time zone to prove times still show in Dhaka time.
5. **Run it the way a reviewer would.** I ran the full stack with `docker compose up --build` on my own machine and
   let CI run on GitHub; both found problems that the cloud workspace had not (see the last rows below).

## Where the AI got it wrong, and how it was caught

| Problem | How it was caught | Fix |
| --- | --- | --- |
| The first manual API run used `dotnet run --no-build` after adding a migration, so the binary had no migration and every query failed with "relation does not exist". | Smoke test with curl right after the change. | Rebuild before running; checked the `__EFMigrationsHistory` table. |
| It added the latest `Scalar.AspNetCore` (3.x), which only supports .NET 10+. | NuGet restore error (NU1202). | Pinned 2.21.0, which supports .NET 8. |
| The branch due report query (GroupBy with a navigation property and record construction) could not be translated by EF Core and returned 500. | Integration test for the due report. | Rewrote it as a grouped aggregate plus a separate name lookup. |
| A fast double click on **Reverse** sent two requests. The server was correct (idempotency key: one reversal), but the UI showed two "reversed" toasts. The button is disabled only after React re-renders, which is too late for a double click. | Browser test with `dblclick`, counting toasts. | A synchronous `useRef` guard before sending, and no toast for a replayed result. |
| The k6 script generated 12-digit mobile numbers once it reached the 1,000th student, so the load test setup failed. | The load test aborted during setup. | Fixed the number format and re-ran with 4,000 students. |
| A browser-test selector (`text=Create branch`) matched the page's intro sentence instead of the button. | Test failed and no branch was created; checked network requests. | Selected the button by role and text. |
| A `receivedAt` without a time-zone offset was read in the server's own time zone (UTC in Docker), six hours off. | QA pass with the API running in the New York time zone. | Read offset-less times as Bangladesh time; unit tests. |
| Security and request-id headers disappeared from error responses, because the exception handler clears headers. | Integration test asking for the header on a 404. | Add headers when the response starts. |
| Cache keys had no namespace, so two deployments (or two test databases) sharing one Redis could read each other's cached lists. | A demo-seed test saw branches from another test's database. | Configurable `Redis:KeyPrefix`; each test fixture uses its own. |
| A raw SQL report used PascalCase column aliases; the EF snake_case convention expected snake_case, so it failed with 500. | Integration test for the receipt audit. | snake_case aliases. |
| Adding error response codes to the OpenAPI annotations silently removed the success schema of five endpoints. | Generating TypeScript types from the OpenAPI document: the frontend no longer compiled. | Declared the 200 response types; CI now checks the generated types are current. |
| The chosen blue and grey failed WCAG colour contrast (4.0-4.3 : 1). | axe accessibility test in Playwright. | Darker colours (5.1 : 1 and above). |
| Dependencies with known vulnerabilities: react-router 6 (open redirect, ReDoS) and old transitive packages in the test projects. | `npm audit` and `dotnet list package --vulnerable` added to CI. | react-router 7, Testcontainers 4, pinned patched transitive packages. |
| The backend Docker image failed to build: the repo-wide `.editorconfig` (analyzer settings, generated-code rules for migrations) is outside the `backend/` build context, so analyzer warnings became errors inside Docker only. | The first real `docker compose up --build` on my machine. | The image build skips analyzers; CI still runs them with the full `.editorconfig`. |
| Vitest also picked up the Playwright specs in `e2e/` and failed on them. | The first CI run on GitHub. | Vitest only runs `src/**/*.test.ts(x)`; Playwright specs run in the end-to-end job. |
| CI and the frontend image used Node.js 20, which is already out of support, with GitHub Actions versions that trigger deprecation warnings. | Warnings in the first CI run. | Node.js 24 LTS, current action versions; Dependabot limited to non-major updates. |

## Ownership

The AI wrote most of the code; the decisions and the checking were mine. I set the scope and the constraints
(English UI, `receivedAt` limited to today, Scalar, UUIDv7, the security and standards pass), reviewed the plan
before any code was written, and pushed for verification at each step rather than accepting "it works": the
lock-removal test for concurrency, the QA pass in another time zone, and running the stack in Docker on my own
machine, which found a build failure the AI had missed.

The parts I made sure I can explain and defend are the ones the assignment is really about: how the per-branch
counter row and the student row lock keep receipt numbers gapless under concurrent requests and multiple API
instances, why idempotency keys are unique in the database and not only checked in code, why payments and
reversals are append-only, and how business dates are fixed to Dhaka time.

Every number in the README (test counts, load test results) comes from runs against real PostgreSQL and Redis,
not from estimates.

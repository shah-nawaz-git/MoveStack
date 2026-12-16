# MoveStack — notes for coding agents

Read `docs/design-decisions.md` first (incl. §13 reconciliation log). It is the source of truth.

## Commands that matter

| Task | Command |
| --- | --- |
| Install | `npm ci` then `dotnet restore` (or `npm run install:all`) |
| Fast gates | `npm run check` (format, build, unit, lint, types, web tests, web build, secret scan) |
| API integration tests | `npm run test:integration:api` (needs Docker; Testcontainers pulls `postgres:18.6-alpine`) |
| Coverage | `npm run coverage:api` (Domain ≥ 90 line+branch, Domain+Application ≥ 85 line) · `npm run coverage:web` (utility/state ≥ 80) |
| Compose | `cp .env.example .env && docker compose up -d --wait` → http://localhost:8080 · `docker compose down -v` |
| E2E | `npm run test:e2e` (against :8080). Dev servers: `$env:E2E_BASE_URL='http://localhost:5173'` first. `npx playwright install chromium` once. |
| Screenshots | `node tests/e2e/screenshots.mjs http://localhost:8080` → `docs/screenshots/` |
| OpenAPI → TS | `npm run openapi:generate && npm run api:types` (CI diffs both outputs) |
| Optimizer benchmark | `npm run bench:api` (= `dotnet run --project tools/MoveStack.Bench -c Release -- --write docs/benchmarks.md`); regenerate when the optimizer or presets change. Not a CI gate — timings are machine-dependent; the determinism column is the assertion. |

## Gotchas learned the hard way

- `dotnet run` locks `MoveStack.Api.exe`; stop the dev API before `dotnet build`/`test`.
- NuGet audit warnings are errors (`TreatWarningsAsErrors`): a new advisory makes `dotnet restore` fail until the pin in `Directory.Packages.props` is bumped. Do not suppress NU19xx; bump to the first patched version (≥ 7 days old).
- The integration test factory's `FakeTimeProvider` must start near real time: the cookie auth ticket is validated against a clock the fake does not control, so a fake date far in the past makes every signed-in user look anonymous.
- The build context for both Dockerfiles is the repo root — only the root `.dockerignore` counts.
- Windows PowerShell `Set-Content` writes ANSI; run `dotnet format` afterwards or `dotnet format --verify-no-changes` fails with `CHARSET`.
- Production cookies: `MoveStack:SecureCookies=SameAsRequest` is required for plain-HTTP localhost (Compose); `Always` otherwise.
- The import endpoint is rate-limited (5/min) — seed E2E data through create + bulk items, not import.
- ESLint `react-hooks` (v7) forbids `setState` directly in effects and ref writes during render; use the "adjust state during render" pattern or event handlers.
- Playwright: `<summary>` has no button role (use `getByText`), `<input type=password>` has no textbox role, `getByLabel('X')` also matches dialogs titled "…X…" — prefer `getByRole`.

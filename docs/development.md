# Development

## Prerequisites

- .NET SDK 10.0.401 (`global.json` pins it; `rollForward: latestPatch`)
- Node.js 24 LTS and npm 11
- Docker Desktop (or any Docker Engine) with Linux containers — used by Compose and by the
  Testcontainers-backed integration tests

Copy `.env.example` to `.env` for Compose. The checked-in values are local-development placeholders,
not secrets. Application settings live in the `MoveStack` section; environment overrides use double
underscores (`MoveStack__SeedDemo`, `MoveStack__MigrateOnStartup`, `MoveStack__TrustForwardedHeaders`,
`MoveStack__OptimizerTimeBudgetSeconds`, `MoveStack__OptimizationWorkerEnabled`).

## Native workflow

```sh
docker compose -f compose.yaml -f compose.dev.yaml up -d db   # PostgreSQL on localhost:5432
dotnet run --project apps/api/MoveStack.Api -- --migrate      # apply migrations, exit
dotnet run --project apps/api/MoveStack.Api                   # API on http://localhost:5080
npm ci
npm run dev --workspace @movestack/web                        # Vite on http://localhost:5173
```

Vite proxies `/api`, `/health` and `/hubs` (WebSocket) to the API. The Development environment
serves `/openapi/v1.json` and uses `SameAsRequest` cookies so plain HTTP works.

## Docker workflow

```sh
cp .env.example .env
npm run compose:config      # validate the resolved model
npm run compose:build       # multi-stage images (sdk 10.0.401 → aspnet 10.0; node 24 → nginx-unprivileged)
npm run compose:up          # db → migrate → api → web, waits for health checks
npm run compose:down        # stop (keeps the pgdata volume)
npm run compose:clean       # stop and remove the volume — destroys data
```

The app is at `http://localhost:8080` (`WEB_PORT`). The database is on an internal network only;
add `compose.dev.yaml` to publish it. Migrations run in the one-shot `migrate` service before the
API starts and are safe to rerun.

## Quality gates

| Script | Purpose |
| --- | --- |
| `npm run install:all` | `npm ci` + `dotnet restore` from lock files |
| `npm run build:api` | Release build, warnings are errors |
| `npm run format:check:api` | `dotnet format --verify-no-changes` |
| `npm run lint:web` / `format:check:web` / `typecheck:web` | ESLint (ts, react-hooks, jsx-a11y), Prettier, `tsc --noEmit` |
| `npm run test:unit:api` | Domain (xUnit + FsCheck) and Application tests |
| `npm run test:integration:api` | API tests against a real PostgreSQL via Testcontainers |
| `npm run test:web` / `coverage:web` | Vitest + Testing Library; coverage thresholds on utility/state code |
| `npm run coverage:api` | Domain ≥ 90 % line+branch; Domain+Application ≥ 85 % line (cobertura in `TestResults/`) |
| `npm run build:web` | Production bundle (three.js in its own lazy chunk) |
| `npm run compose:config` / `compose:build` / `compose:up` / `compose:down` | Compose lifecycle |
| `npm run test:e2e` | Playwright + axe against `E2E_BASE_URL` (default `http://localhost:8080`) |
| `npm run audit:api` / `audit:web` | Vulnerability reports (NuGet transitive, npm high+) |
| `npm run scan:secrets` | Working-tree secret scan (`scripts/secret-scan.mjs`) |
| `npm run openapi:generate` / `api:types` | Regenerate the OpenAPI document and the TypeScript path types |
| `npm run check` | The fast gates chained |

To run the E2E suite against the dev servers instead of Compose:
`E2E_BASE_URL=http://localhost:5173 npm run test:e2e` (PowerShell: `$env:E2E_BASE_URL='http://localhost:5173'; npm run test:e2e`).
Install the browser once with `npx playwright install chromium`.

## Migrations

```sh
dotnet ef migrations add MigrationName --project apps/api/MoveStack.Infrastructure --startup-project apps/api/MoveStack.Api
```

The local tool manifest pins `dotnet-ef` 10.0.12. Migrations are checked in and applied by
`--migrate` (or `MoveStack:MigrateOnStartup=true`).

## Project layout

```
apps/api/MoveStack.{Domain,Application,Infrastructure,Api}
apps/web                      React app (tests colocated as *.test.ts[x])
tests/api-unit                Domain + Application xUnit projects
tests/api-integration         WebApplicationFactory + Testcontainers
tests/e2e                     Playwright specs (desktop + mobile projects)
tests/fixtures                geometry cases shared by the C# and TypeScript validators
examples/                     demo documents (movestack.export/1)
docs/                         architecture, optimizer, geometry, security, accessibility, API
```

## Notes

- `.npmrc` sets `legacy-peer-deps=true` only because `eslint-plugin-jsx-a11y` 6.10 has not yet
  declared ESLint 10 in its peer range; it runs correctly.
- The API's `dotnet run` binary is locked while running; stop it before `dotnet build`/`test`.

# Architecture

```
browser (React 19 + TypeScript, Vite)
   │  same origin: /api, /hubs/optimization, /health
   ▼
nginx (unprivileged) ── static bundle + reverse proxy (WebSocket upgrade for SignalR)
   │
   ▼
ASP.NET Core 10 API (minimal APIs, Identity cookies, SignalR hub, background worker)
   │  EF Core 10 (Npgsql)
   ▼
PostgreSQL 18
```

Everything runs locally with Docker Compose; there are no external services, APIs or telemetry.

## Backend layers

| Project | Responsibility | Depends on |
| --- | --- | --- |
| `MoveStack.Domain` | Entities (plain classes) and the pure packing domain: units of geometry, `LayoutValidator`, `LoadingSequence`, `Optimizer`, `PlanEvaluation`, `Fingerprint`. **No package references.** | — |
| `MoveStack.Application` | Use cases (projects, items, planning, shares, transfer, accounts), transport DTOs, FluentValidation validators, unit conversion, ownership (`OwnerKey`, `OwnedBy`), store interfaces, `JobQueueSignal`. | Domain, FluentValidation |
| `MoveStack.Infrastructure` | `MoveStackDbContext` (Identity + domain tables), EF configurations and migrations, stores, `GuestSessionService`/sweeper, `OptimizationWorker`. | Application, EF Core, Npgsql, Identity |
| `MoveStack.Api` | Host: Program.cs pipeline, endpoints, SignalR hub + notifier, Problem Details, antiforgery, rate limiting, security headers, health checks, OpenAPI (Development only). | Infrastructure, Serilog |

Transport models are records in Application; EF entities never leave the API.

## Ownership and sessions

* Every project has exactly one owner: `OwnerUserId` (Identity user) **xor** `GuestSessionId`
  (database check constraint).
* `GuestSessionMiddleware` resolves the `ms_guest` cookie (SHA-256 hash lookup, 30-day sliding
  expiry touched at most hourly) and the authenticated user into a scoped `CurrentOwner`.
* Every store method takes an `OwnerKey` and filters through one extension, `OwnedBy`. Plans, jobs
  and share links are reached only by joining to an owned project. Nothing loads private data by id
  alone; a wrong id is a 404, never a 403.
* `POST /api/account/claim-guest-projects` moves the current guest session's projects to the
  signed-in user in one `UPDATE … WHERE GuestSessionId = @guest`; idempotent.
* An hourly sweeper deletes expired guest sessions; projects cascade.

## Data model

`Projects` (1:1 `CargoSpaces`, 1:n `ItemTypes`, `Version` concurrency token, nullable
`SelectedPlanId`) · `OptimizationJobs` (status, stage, progress, fingerprint, seed, attempt,
sanitized error code/detail, `InputSnapshotJson`) · `Plans` (candidate index, label, strategy,
summary, metrics, `PlacementsJson`, immutable `GeneratedPlacementsJson`, `UnplacedJson`,
`WarningsJson`, `ScoreBreakdownJson`, `Version`) · `LoadingProgress` (per plan) · `ShareLinks`
(token hash + 6-char prefix, expiry, revocation) · `GuestSessions` · ASP.NET Identity tables.

Indexes back real queries: `Projects(OwnerUserId, UpdatedAt desc)`, `Projects(GuestSessionId)`,
`OptimizationJobs(Status, CreatedAt)` (worker claim), `OptimizationJobs(ProjectId, Fingerprint)`
(idempotent submit), unique `ShareLinks(TokenHash)` and `GuestSessions(TokenHash)`,
`GuestSessions(LastSeenAt)`.

All timestamps are UTC `timestamptz`; the client renders them in the viewer's locale.

## Job execution

1. `POST /api/projects/{id}/optimizations` validates, snapshots the project into
   `InputSnapshotJson`, computes the fingerprint and either returns an existing
   queued/running/succeeded job (200) or inserts a `queued` job (202) and pulses `JobQueueSignal`.
2. `OptimizationWorker` (one `BackgroundService` per process) claims the oldest queued job with a
   conditional `UPDATE … WHERE Status = 'Queued'` (`Attempt + 1`), runs `Optimizer.Run` on the
   thread pool with a linked cancellation token (host shutdown + per-job cancellation polled every
   400 ms + the optimizer's own time budget), and persists candidates plus the terminal status in
   **one transaction**. On success the top candidate becomes the project's selected plan.
3. Progress stages `validating → trying_layouts → scoring → saving → completed` are persisted and
   pushed to SignalR group `job:{id}`.
4. Restart policy: at startup `Running` jobs are re-queued while `Attempt < 2`, otherwise failed
   with `interrupted`. Startup recovery retries a few times with back-off if the database is still
   migrating; it never crashes the host.
5. Failure codes: `invalid_input`, `no_feasible_layout` (the candidate with its unplaced reasons is
   still stored so the UI can explain), `cancelled`, `time_budget_exceeded`, `interrupted`,
   `internal_error`. Stack traces never leave the server.

Horizontal scaling is **not** supported: two API replicas would both run a worker. The worker is
isolated behind `IPlanningStore`/`IOptimizationNotifier` so it could move to its own host later.

## SignalR and recovery

The hub at `/hubs/optimization` exposes `JoinJob(jobId)`; it re-checks ownership from the
connection's cookies before adding the connection to the job group. The browser treats the hub as
an accelerator only: `useJob` polls every 1.5 s while a job is active, hub messages patch the cached
job and trigger refetches, and if the hub cannot connect the UI keeps polling. Refreshing the page
during or after a job resumes from `GET /api/optimizations/{id}` and the project's `latestJob`.

## Manual editing

The browser keeps a Zustand editor store (draft placements, selection, undo/redo ring of 50) and
validates every change with the TypeScript mirror of the domain validator for instant feedback.
`PUT /api/plans/{id}/placements` requires `expectedVersion`, re-runs the authoritative validator
and loading-sequence check on the server, and returns 422 with the first useful reason per item or
409 with `currentVersion` on a stale version. `POST /reset` restores the immutable generated
placements. The persisted plan is the only thing the viewer, checklist, print and share pages
render.

## Frontend structure

```
apps/web/src
  api/        typed fetch layer (CSRF middleware, Problem Details, TanStack Query hooks, SignalR hook)
  units/      exact conversions + strict input parsing
  geometry/   pure validator mirror (no Three.js)
  editor/     Zustand editor store
  components/ui      design-system primitives (Radix for dialog/tabs/switch/radio)
  components/plan    PlanViewer (3D lazy chunk / 2D SVG / text), scene, inspector, candidate cards
  features/   space form, item editor, plan editor, job progress, sharing
  pages/      routes (lazy)
```

Routes: `/` landing, `/start` wizard, `/projects`, `/projects/:id` (items · plans · 3D workspace ·
share tabs), `/projects/:id/load` loading-day mode, `/projects/:id/print`, `/s/:token` shared,
`/account`, `/settings`, `*` 404.

## Deployment (Compose)

`db` (postgres:18.6-alpine, named volume, `pg_isready` health check, internal network only) →
`migrate` (API image, `--migrate`, runs `Database.MigrateAsync` and exits; safe to rerun) → `api`
(non-root `app` user, `/health/ready` check, `MoveStack__TrustForwardedHeaders=true` because nginx
is the only ingress on an isolated network) → `web` (nginx-unprivileged serving `dist`, proxying
`/api`, `/health`, `/hubs` with WebSocket upgrade, adding the security headers). Only the web
port is published. Logs are `json-file`, 10 MB × 3.

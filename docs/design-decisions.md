# MoveStack — Design Decisions (V1)

This document records the decisions that every part of the codebase must follow.
It is the source of truth when another document, comment, or test disagrees.
Later documents (`architecture.md`, `optimizer.md`, `geometry-and-units.md`,
`security.md`, `accessibility.md`) expand on these decisions; they must not
contradict them.

## 1. Toolchain and pinned versions

Verified on 2026-10-03 against the official registries. Only stable releases
published at least seven days before that date are used. Direct dependencies are
pinned exactly; lock files are committed.

### Backend (.NET)

| Component | Version |
| --- | --- |
| .NET SDK (`global.json`) | 10.0.401 (roll-forward `latestPatch`) |
| Target framework | `net10.0` (LTS) |
| Microsoft.EntityFrameworkCore / .Design / Identity.EntityFrameworkCore | 10.0.12 |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.3 |
| Microsoft.AspNetCore.OpenApi | 10.0.12 |
| Microsoft.Extensions.ApiDescription.Server (build-time OpenAPI) | 10.0.12 |
| Microsoft.AspNetCore.SignalR.Client (tests) | 10.0.12 |
| Serilog.AspNetCore | 10.0.0 |
| FluentValidation | 12.1.1 |
| xunit / xunit.runner.visualstudio / Microsoft.NET.Test.Sdk | 2.9.3 / 3.1.5 / 18.10.1 |
| FsCheck.Xunit | 3.4.0 |
| coverlet.collector | 10.1.0 |
| Testcontainers.PostgreSql | 4.15.0 |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.12 |

Central package management (`Directory.Packages.props`) is used so there is one
version per package. `Directory.Build.props` enables nullable reference types,
implicit usings, `TreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, and the
latest analyzer level.

### Frontend (npm, Node 24 LTS)

| Package | Version |
| --- | --- |
| typescript | 6.0.3 (final JS-based line; `typescript-eslint` supports `<6.1`) |
| react / react-dom | 19.3.0 |
| vite / @vitejs/plugin-react | 8.3.1 / 6.1.1 |
| react-router | 8.4.0 (library/data mode; `RouterProvider` from `react-router/dom`) |
| @tanstack/react-query | 5.104.1 |
| react-hook-form / zod / @hookform/resolvers | 7.89.0 / 4.6.5 / 5.9.1 |
| three / @types/three | 0.186.1 / 0.186.0 |
| @react-three/fiber / @react-three/drei | 9.8.1 / 10.7.9 |
| zustand | 5.0.15 (editor and sequence-player state only) |
| @microsoft/signalr | 10.0.11 |
| openapi-typescript / openapi-fetch | 7.13.0 / 0.17.0 |
| @radix-ui/react-* (dialog, tooltip, switch, radio-group, tabs, slider) | latest 1.x stable at install time, ≥7 days old |
| lucide-react | 1.48.0 |
| @fontsource-variable/space-grotesk, @fontsource-variable/inter, @fontsource-variable/jetbrains-mono | latest stable, self-hosted (no external font CDN) |
| vitest / @vitest/coverage-v8 | 5.0.2 |
| @testing-library/react / user-event / jest-dom / jsdom | 16.3.3 / 14.6.7 / 7.0.1 / 30.1.1 |
| @playwright/test / @axe-core/playwright | 1.63.0 / 4.13.0 |
| eslint / typescript-eslint / prettier | 10.11.0 / 8.71.0 / 3.9.9 |

Not used: `vite-plugin-pwa` (no service worker in V1 — see §12), `react-router-dom`
(removed in v8), any analytics or telemetry package.

### Containers

| Image | Tag (pin by digest in Dockerfiles/compose where maintainable) |
| --- | --- |
| postgres | `18.6-alpine` |
| mcr.microsoft.com/dotnet/sdk | `10.0.401-noble` |
| mcr.microsoft.com/dotnet/aspnet | `10.0-noble-chiseled` (non-root, no shell) |
| node | `24.21.0-alpine` (web build stage) |
| nginxinc/nginx-unprivileged | `1.30-alpine` (stable branch, non-root) |
| mcr.microsoft.com/playwright | `v1.63.0-noble` (E2E runner only) |

## 2. Repository layout

```
MoveStack/
  MoveStack.slnx
  global.json  Directory.Build.props  Directory.Packages.props  .editorconfig
  package.json (npm workspaces: apps/web, tests/e2e; root scripts = quality gates)
  apps/
    api/
      MoveStack.Domain/          pure C#: units, geometry, validation, optimizer, scoring, sequence. No package refs.
      MoveStack.Application/     use cases, ports (interfaces), transport DTOs, validators, authorization, job orchestration
      MoveStack.Infrastructure/  EF Core DbContext, Identity, migrations, repositories, background worker, hashing
      MoveStack.Api/             ASP.NET Core host: minimal API endpoints, SignalR hub, middleware, Program.cs, openapi/v1.json
      Dockerfile
    web/                         Vite + React + TS (strict). Unit tests colocated as *.test.ts(x).
      Dockerfile  nginx/ (nginx.conf template)
  tests/
    api-unit/MoveStack.Domain.Tests/       xUnit + FsCheck. Independent re-verification of plans.
    api-unit/MoveStack.Application.Tests/
    api-integration/MoveStack.Api.IntegrationTests/  WebApplicationFactory + Testcontainers PostgreSQL
    e2e/                                   Playwright + axe-core, run against the Compose stack
  docs/  examples/  .github/workflows/ci.yml  compose.yaml  compose.e2e.yaml
```

Frontend unit tests are colocated with the code they test (idiomatic for
Vitest); `tests/web-unit` is intentionally not a separate folder. Everything
else follows the suggested layout.

## 3. Canonical units and limits

* Length is persisted and computed as **integer millimetres** (`int`).
* Mass is persisted and computed as **integer grams** (`int`).
* The API accepts measurements as `{ "value": number, "unit": "mm|cm|m|in|ft_in" }`
  (for `ft_in`, `value` is total inches; the UI composes feet and inches) and
  `{ "value": number, "unit": "g|kg|lb" }` for mass. Conversion to canonical
  integers happens once, at the API boundary, using decimal arithmetic and
  round-half-away-from-zero. Responses always carry canonical integers; the
  client converts for display only and never round-trips displayed values back
  as the source of truth.
* Conversion constants: 1 in = 25.4 mm (exact), 1 ft = 12 in, 1 lb = 453.59237 g (exact).
* Limits (inclusive):
  * item dimension: 10 mm … 10 000 mm;
  * cargo-space dimension: 100 mm … 30 000 mm;
  * item mass: 1 g … 2 000 000 g; cargo payload (optional): 1 000 g … 100 000 000 g;
  * max supported load (optional): 1 g … 2 000 000 g;
  * quantity: 1 … 100; expanded instances per project: ≤ 100;
  * item types per project: ≤ 100; label ≤ 80 chars; note ≤ 500 chars;
    project name ≤ 120 chars; colour must match `^#[0-9a-f]{6}$`.
* Transport numbers that are NaN, ±Infinity, negative, zero (for required
  measurements), or outside limits are rejected with a 400 Problem Details
  listing the offending field.

## 4. Coordinate system and geometry model

* Right-handed, Y-up. Origin is the interior floor corner at the **back-left**
  of the space when standing at the door looking in.
* `x` runs across the width `0..W`, `y` up `0..H`, `z` from the back wall `0`
  towards the door face at `z = D`. The door is always the `+Z` face.
  "Behind" means smaller `z`; "nearer the door" means larger `z`.
* A placement is `{ instanceId, x, y, z, rotation }`. The rotated extents
  `(ex, ey, ez)` are a permutation of the item's `(width, height, depth)`:

  | rotation | ex | ey | ez |
  | --- | --- | --- | --- |
  | 0 | w | h | d |
  | 1 | d | h | w |
  | 2 | w | d | h |
  | 3 | h | d | w |
  | 4 | d | w | h |
  | 5 | h | w | d |

  Rotations 0 and 1 keep the item's own height axis vertical and are the only
  ones allowed when `mustStayUpright` is true. Rotations producing identical
  extents are de-duplicated (lowest index kept).
* All comparisons are on integers; the overlap tolerance is therefore **0 mm**:
  two boxes overlap only if their open intervals intersect on all three axes.
  Exact face contact is allowed.
* Door feasibility: the rotated `ex ≤ doorWidth` and `ey ≤ doorHeight`.
* Support: a placement with `y > 0` must rest on items whose top face is at
  exactly `y`; the supported footprint area (sum of XZ intersections with those
  top faces) must be at least **70 %** of the item's footprint. Floor
  placements (`y = 0`) are always supported. Items with
  `canHaveItemsOnTop = false` and items marked `fragile` contribute no support
  area and accept no load.
* Load accounting is conservative: the full weight of an item plus everything
  it carries is attributed to **each** of its direct supporters. `maxSupportedLoad`
  (when set) bounds that accumulated load.
* Total placed mass ≤ cargo payload when a payload is configured.

## 5. Optimizer (deterministic extreme-point heuristic, `algorithmVersion = "ep-v1"`)

* Input is normalised to a canonical snapshot (sorted item types, canonical
  integers). `fingerprint = SHA-256(snapshot JSON + algorithmVersion + seed)`.
* `seed` is a user-visible 32-bit integer (default 1). Together with the
  snapshot and algorithm version it fully determines the output.
* Strategies: six orderings (volume desc, largest face desc, longest edge desc,
  weight desc, constraint count desc, unload priority then volume) × two
  extreme-point selection rules (floor-first: lowest `y`, then lowest `z`, then
  lowest `x`; back-first: lowest `z`, then lowest `y`, then lowest `x`) = 12
  attempts. A seeded `System.Random` is used only for deterministic tie
  perturbation inside a strategy. Candidates with identical placements are
  de-duplicated; the top **5** distinct candidates are persisted.
* Unload priority (`NeedFirst`, `Normal`, `NeedLast`): `NeedLast` items are
  preferred deeper (small `z`), `NeedFirst` nearer the door. This influences
  ordering and scoring only; it never overrides a physical constraint.
* Extreme points use the three positive box corners plus Crainic-style projections
  along each applicable negative axis onto the nearest placed face or the cargo
  boundary. Duplicate/interior/out-of-bounds points are removed and the active
  selection rule truncates the set when the configured limit is reached.
* Hard bounds: 10 s wall-clock budget per job (configurable), cancellation
  token checked between placements, ≤ 100 instances, ≤ 4 000 extreme points,
  ≤ 12 attempts, ≤ 5 persisted candidates, ≤ 20 progress events per job.
* Failure codes persisted on the job: `invalid_input`, `no_feasible_layout`,
  `cancelled`, `time_budget_exceeded`, `interrupted`, `internal_error`. A budget
  expiry before one completed attempt is `time_budget_exceeded`; after a
  completed attempt it returns the available candidates as truncated. Attempts
  discarded by the validator or loading-sequence check are reported by
  `OptimizationResult.DiscardedAttempts`.
* Unplaced reasons (per instance): `exceeds_interior`, `exceeds_door`,
  `payload_exceeded`, `no_free_region`, `no_valid_support`,
  `supported_load_exceeded`.

### Scoring

Every candidate returns a breakdown of components in `[0, 1]`:
`placedRatio`, `volumeUtilization`, `payloadUtilization`, `balance`
(1 − normalised horizontal centre-of-mass offset), `stability` (mean support
ratio, floor = 1), `accessibility` (NeedFirst items not blocked towards the
door / NeedLast items behind), and `compactness` (placed volume divided by the
placed bounding-box volume). `total = Σ weightᵢ·componentᵢ` with weights
0.40 / 0.15 / 0.05 / 0.10 / 0.10 / 0.15 / 0.05. Without a payload limit,
payload utilisation is zero and its 0.05 weight moves to volume utilisation.
Warnings use the stable codes `need_first_blocked`, `need_last_blocking`,
`heavy_above`, `low_support`, `payload_near_limit`, and `tall_stack`.

Ranking: by `placedCount` desc, then `total` desc, then fewer warnings, then
attempt index asc. A high utilisation can therefore never outrank a candidate
that places more items. Each candidate also carries a plain-language
`summary` sentence generated from the breakdown and warnings.

### Loading sequence

Dependency edges: supporter → supported; `B → A` when `B` is entirely behind
`A` (`B.zMax ≤ A.zMin`) and their XY projections intersect. Topological sort
with deterministic tie-break (smaller `z`, then smaller `y`, then smaller `x`,
then instance id). A cycle is a validation failure (`sequence_cycle`), never
silently resolved. The animation plays the persisted sequence; it never
recomputes positions.

## 6. Ownership, identity, sessions

* All entity IDs are `Guid` version 7 generated server-side; nothing sequential
  is exposed.
* `Project.OwnerUserId` (Identity user id) XOR `Project.GuestSessionId` — a
  database check constraint enforces exactly one is set.
* Guest session: cookie `ms_guest`, HttpOnly, SameSite=Lax, Secure outside
  Development (policy `MoveStack:SecureCookies`: `Always` default, or
  `SameAsRequest` for plain-HTTP localhost deployments such as the bundled Compose
  stack � see �13), 32 random bytes base64url; only the SHA-256 hash is stored.
  Expiry is **30 days sliding** from last activity (touched at most once per
  hour). Expired guest sessions and their projects are purged by a background
  sweep; the UI shows the expiry date on guest projects.
* Registered users: ASP.NET Core Identity, cookie auth (`ms_auth`), 14-day
  sliding, same flags. No email delivery exists in V1: no confirmation, no
  reset; password change for the signed-in user is supported.
* `POST /api/account/claim-guest-projects` moves every project of the current
  guest session to the signed-in user; idempotent (re-running with no guest
  projects is a 200 with `claimed: 0`).
* `ICurrentOwner` resolves `{ UserId?, GuestSessionId? }` once per request; every
  repository/query method takes it and filters by it. There is no code path
  that loads a project by id alone.

## 7. CSRF, headers, rate limits

* Antiforgery (double-submit): `GET /api/antiforgery/token` issues the cookie
  and returns `{ token }`; the SPA sends it in `X-CSRF-TOKEN` on every unsafe
  request. An endpoint filter validates all `POST/PUT/PATCH/DELETE` under
  `/api` (including login/register — login CSRF is in scope); only the public
  share `GET` and health endpoints are anonymous and safe.
* Security headers on every response (API and nginx):
  `Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; worker-src 'self' blob:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'`,
  `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`,
  `Permissions-Policy: camera=(), microphone=(), geolocation=()`. No `unsafe-eval`,
  no `unsafe-inline`; React applies styles via the CSSOM, which CSP does not block.
* Rate limits (ASP.NET rate limiter, partitioned by client IP, rejection 429):
  `auth` 10/min, `share-resolve` 30/min, `import` 5/min, `optimize` 12/min.
  Behind the Compose nginx proxy the API runs with
  `MoveStack:TrustForwardedHeaders=true` (isolated internal network, nginx is
  the only ingress) so `X-Forwarded-For/Proto` identify the real client; the
  default is `false` so a directly exposed API never trusts spoofable headers.
* Ownership failures return **404**, never 403, so a guessed id does not confirm
  that a resource exists. Requests with no identity at all (no user, no guest)
  return 401 on owner-scoped endpoints; `POST /api/projects` and
  `POST /api/session/guest` create a guest session instead.
* Request body limit 1 MiB globally; import limit 512 KiB.

## 8. Persistence model (EF Core, PostgreSQL)

Tables: `AspNet*` (Identity), `GuestSessions`, `Projects`, `CargoSpaces` (1:1
with project), `ItemTypes`, `OptimizationJobs`, `Plans`, `LoadingProgress`,
`ShareLinks`.

* `Plans.Placements` and `Plans.GeneratedPlacements` are `jsonb` arrays of
  placement records (the generated copy is immutable and backs "reset").
  `Plans.ScoreBreakdown`, `Plans.Warnings`, `Plans.Unplaced` are `jsonb`.
* Optimistic concurrency: `Projects.Version` and `Plans.Version` (`int`,
  incremented on every write, supplied by clients as `expectedVersion`).
  Conflict → 409 Problem Details including the current version.
* Timestamps are `timestamptz`, always UTC.
* Indexes: `Projects(OwnerUserId, UpdatedAt desc)`, `Projects(GuestSessionId)`,
  `OptimizationJobs(Status, CreatedAt)` (worker claim),
  `OptimizationJobs(ProjectId, Fingerprint)` (idempotent submit),
  `ShareLinks(TokenHash)` unique, `GuestSessions(TokenHash)` unique,
  `GuestSessions(LastSeenAt)` (purge).

## 9. Jobs and worker

* `POST /api/projects/{id}/optimizations` validates, computes the fingerprint
  and either returns the existing `queued|running` job for that fingerprint
  (HTTP 200) or inserts a new `queued` job (HTTP 202). A `succeeded` job with
  the same fingerprint is also returned as-is unless `force: true`.
* One in-process `BackgroundService` worker claims the oldest queued job with
  an atomic conditional update (`status = queued → running`, `Attempt + 1`),
  runs the optimizer on a thread-pool thread with a linked cancellation token
  (job cancellation + host shutdown + time budget), and persists candidates and
  the terminal status in one transaction.
* Startup policy: jobs found `running` are re-queued if `Attempt < 2`, otherwise
  marked `failed` with code `interrupted`.
* Progress stages (`validating`, `trying_layouts`, `scoring`, `saving`,
  `completed`) are persisted on the job and pushed via SignalR hub
  `/hubs/optimization` (group per job id; joining requires ownership of the
  job's project). Clients always reconcile with `GET /api/optimizations/{id}`.
* Horizontal scaling is **not** supported in V1 and is documented as such.

## 10. Plans, manual edits, checklist

* `PUT /api/plans/{id}/placements` with `{ expectedVersion, placements[] }`
  re-runs the authoritative validator; invalid → 422 with the first useful
  reason per offending instance; stale version → 409.
* `POST /api/plans/{id}/validate` returns validation without saving.
* `POST /api/plans/{id}/reset` restores `GeneratedPlacements`.
* `PUT /api/projects/{id}/selected-plan`.
* Loading progress: `PUT /api/plans/{id}/progress` `{ loadedInstanceIds[] }`
  stored per plan for the owner; for shared read-only views progress is kept
  in the browser only (`localStorage`, contains no secrets).

## 11. Sharing, export, import

* Share token: 32 random bytes base64url, shown once; `SHA-256` hash stored.
  Expiry choices 1 / 7 / 30 days, default 7. `GET /api/share/{token}` returns
  only: project name, cargo space, item types (label, dimensions, mass, flags,
  colour — item notes are **never** shared), the selected plan, warnings, and expiry. Any
  miss (unknown, expired, revoked) is the same 404 Problem Details.
* Export `GET /api/projects/{id}/export` → `{ "schema": "movestack.export/1", ... }`.
  Import `POST /api/projects/import` validates size, schema, counts and limits,
  then creates everything in one transaction; any failure rolls back.
* Print view (`/projects/:id/print`) and CSV checklist are produced client-side
  from the same plan data. PNG snapshot uses the deterministic camera preset
  with `preserveDrawingBuffer` only for the snapshot render.

## 12. Frontend architecture

* Routes: `/` landing, `/start` wizard, `/projects` dashboard,
  `/projects/:id` workspace (items, generate, candidates, 3D editor tabs),
  `/projects/:id/load` loading-day mode, `/projects/:id/print`,
  `/s/:token` shared plan, `/account`, `/settings`, `*` 404.
* Data: TanStack Query over a small typed `fetch` wrapper (`src/api/http.ts`) whose
  route paths are checked against the generated `schema.d.ts` from the checked-in
  `apps/api/MoveStack.Api/openapi/v1.json` (`npm run api:types`); response DTOs are
  hand-typed in `src/api/types.ts`. (`openapi-fetch` was dropped: one dependency fewer
  for a thin client that needs CSRF retry and Problem Details handling anyway.)
  Zustand holds only editor state (selection, draft placements, undo/redo ring
  of 50 entries) and sequence-player state.
* 3D: lazy-loaded `@react-three/fiber` scene; one mesh per item sharing a single
  `BoxGeometry` and cached per-colour materials (= 100 draw calls � simpler than
  instancing and it keeps per-item pointer events for dragging), pure geometry helpers in `src/geometry/*` (no Three imports) mirrored from
  the C# validator and tested with Vitest.
* Fallbacks: WebGL probe → 2D orthographic SVG plan (top and side views) and
  the textual plan; `prefers-reduced-motion` → static step mode (no tweening);
  neither blocks the rest of the app.
* No service worker in V1; an online/offline banner reports connection state.
  Offline operation is a roadmap item, not a claim.
* Styling: CSS variables design tokens + CSS Modules; dark (default) and light
  themes via `data-theme`; Radix primitives for dialogs/tabs/switches/radio groups.

## 13. Reconciliation log (decisions changed during implementation)

* **Cookie Secure policy is configurable.** The clean-room Compose run (Production
  environment, nginx ? Kestrel over plain HTTP on localhost) failed with
  `AntiforgeryOptions.Cookie.SecurePolicy = Always, but the current request is not an SSL request`.
  `MoveStack:SecureCookies` (`Always` | `SameAsRequest`) now drives the auth, CSRF and guest
  cookies; Compose sets `SameAsRequest` with a comment, and any non-localhost host must
  terminate TLS in front of nginx and use `Always`. Pinned by `CookiePolicyTests`.
* **`Projects.Version` is application-managed.** EF initially treated it as a
  database-generated concurrency token and raised `DbUpdateConcurrencyException` on every
  item write; the model now increments it in code and uses it as a plain concurrency token.
* **Job and plans are saved in two steps** (job first, then plans referencing the
  persisted job id) because the required FKs both ways produced an EF circular-dependency
  error inside one `SaveChanges`; both steps run inside the same transaction.
* **`.dockerignore` lives at the repository root.** Docker only reads the ignore file of
  the build context, so per-app ignore files were silently unused and host `obj/` output
  leaked into the image (Windows `project.assets.json` broke `dotnet publish` on Linux).
  The API image also copies `.editorconfig` (so the `Migrations/*.cs` generated-code rule
  applies) and `examples/` (embedded demo document).
* **Worker startup tolerates a not-yet-migrated database** and retries with back-off
  instead of failing the host; the test factory migrates before starting the host, exactly
  like the Compose `migrate` service.
* **Import endpoint rate limit** (5/min) made it unsuitable as the E2E seeding path, so the
  Playwright helper seeds through the normal create + bulk-items endpoints; import/export
  round-trips stay covered by the integration tests.
* **Unplaced reason priority.** A payload-pressure candidate may legitimately report
  `no_free_region` or `supported_load_exceeded` for the overweight item depending on the
  strategy's placement order; the Demo B assertions accept any documented reason while
  requiring `payload_exceeded` to appear in at least one retained candidate.
* **Light theme accent darkened** to `#047a90` with white on-accent text after axe flagged
  3.8:1 contrast for small link text.
* **Optimizer benchmark tool** (`tools/MoveStack.Bench`, in the solution, not in CI). Runs seven
  preset-built scenarios plus a seed sweep with warm-up and median-of-N timing, verifies
  byte-identical candidates across runs, and writes `docs/benchmarks.md`. Added because the
  `OptimizerTests` timings were Debug-build xUnit output only and never recorded; the Release
  numbers are roughly an order of magnitude lower. The seed sweep showed the studio-move result
  is identical for seeds 1–5 (distinct sort keys leave nothing for the tie-break shuffle to
  change), which is now stated rather than implied.
* **ASP.NET Core / EF Core packages 10.0.12 → 10.0.16** after NuGet audit (NU1902/NU1903, treated
  as errors) flagged CVE-2026-136581 and CVE-2026-70159 in Identity and SignalR packages; 10.0.16
  is the first patched version. The bump exposed a test-only clock mismatch: the integration
  factory pinned `FakeTimeProvider` at 2026-10-03, and with 10.0.16 the cookie ticket is issued
  and validated with different clocks, so a 14-day ticket "issued" months ago was already expired
  and registered users silently fell back to guest/anonymous. The fake clock now starts at the
  real current time; every test already used it relatively (`Advance`), none used the literal date.

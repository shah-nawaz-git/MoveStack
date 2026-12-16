# MoveStack

**Describe what you need to move, generate a credible packing plan, understand exactly how to load
it, and carry the plan with you on moving day.**

MoveStack is a full-stack web application for planning how boxes, furniture and appliances fit into
a van, a self-storage unit or any rectangular space. It runs a deterministic, constraint-aware
packing heuristic on the server, shows the result in an interactive 3D workspace (with a 2D and text
fallback), animates a practical loading sequence, lets you drag items around with every move
validated, and produces a phone-friendly loading checklist and read-only share links.

No account is required — guests get 30 days — and nothing leaves your machine: the whole product
runs locally with Docker Compose.

![3D workspace](docs/screenshots/workspace-editor-1440.png)

<details>
<summary>More screenshots (real application, seeded demo data)</summary>

| | |
| --- | --- |
| ![Landing](docs/screenshots/landing-1440.png) | ![Wizard](docs/screenshots/wizard-items-1440.png) |
| ![Candidates](docs/screenshots/plans-1440.png) | ![Loading day (mobile)](docs/screenshots/loading-day-390.png) |
| ![2D fallback](docs/screenshots/workspace-2d-1024.png) | ![Light theme](docs/screenshots/settings-light-1440.png) |

</details>

## Try it in five minutes

```sh
git clone <this repository> && cd MoveStack
cp .env.example .env            # placeholder values; see docs/development.md
docker compose up -d --wait     # postgres → migrate → api → web
```

Open <http://localhost:8080>, press **Try the demo move** (or **Start planning**), and you will land
on the candidate plans for "Studio apartment into a medium van": 19 items including an upright
fragile TV, a non-stackable mattress and bicycle, a desk with a 40 kg load limit, and suitcases
marked *Need first*. Compare the candidates, open one in 3D, play the loading sequence, drag or
nudge an item (the layout turns red and explains why if it is invalid), save, create a share link,
and open **Loading day** on your phone.

Tear down with `docker compose down -v`.

## What it does

- **Guest onboarding wizard** — pick a van/storage preset or type your own measurements in metric
  or imperial, add items from editable presets or by hand with fast keyboard entry, set handling
  rules (upright, fragile, stackable, max load, *Need first / Need last*).
- **Deterministic optimizer** — twelve extreme-point strategies, every placement checked against
  the interior, the door, overlap, 70 % support, stacking rules, carried load and payload; up to
  five distinct candidates ranked by items placed first, then a transparent score. Same input, same
  seed, same plans. Impossible items come back with specific reasons, not errors. Measured on
  preset-built scenarios in [docs/benchmarks.md](docs/benchmarks.md).
- **Honest background jobs** — persistent queue, cancellation, restart recovery, SignalR progress
  with REST as the source of truth; refresh any time.
- **3D workspace** — React Three Fiber scene with transparent walls, door marker, floor grid,
  labels on demand, exploded view, sequence player (play/pause/step/speed), deterministic camera
  preset and PNG snapshot. Drag, nudge (1 cm / 10 cm), rotate in valid 90° steps, undo/redo (50),
  reset to generated, save with optimistic concurrency; the server re-validates everything.
- **Graceful degradation** — automatic 2D orthographic SVG views and an ordered textual plan when
  WebGL is unavailable or forced off; reduced motion replaces animation with static steps.
- **Loading day** — large-touch-target checklist with step *N of M*, where each item goes, handling
  flags, persisted progress, undo and filters; print/PDF plan and CSV export.
- **Sharing and portability** — expiring, revocable, read-only links (token hashed at rest,
  `noindex`), versioned JSON export and transactional import, account claim of guest projects.
- **Security** — Identity cookie auth, double-submit CSRF, ownership-scoped queries (guessed ids
  are 404s), rate limits, strict CSP without `unsafe-*`, sanitized Problem Details, secret-free logs.

## Architecture in one paragraph

An ASP.NET Core 10 API (minimal APIs, EF Core 10, PostgreSQL 18, ASP.NET Identity, SignalR, one
in-process background worker) with a dependency-free domain assembly containing the geometry
validator, the optimizer, scoring and the loading-sequence sort. A React 19 + TypeScript SPA (Vite,
React Router, TanStack Query, React Hook Form/Zod-style validation, a small Zustand editor store,
Three.js via React Three Fiber) talks to it on the same origin behind nginx. Details:
[docs/architecture.md](docs/architecture.md), [docs/optimizer.md](docs/optimizer.md),
[docs/geometry-and-units.md](docs/geometry-and-units.md), [docs/security.md](docs/security.md),
[docs/accessibility.md](docs/accessibility.md), [docs/api.md](docs/api.md),
[docs/design-decisions.md](docs/design-decisions.md), [docs/benchmarks.md](docs/benchmarks.md) (measured placement, utilisation and timing on preset scenarios).

## Development and tests

See [docs/development.md](docs/development.md). The short version:

```sh
npm run install:all          # npm ci + dotnet restore
npm run check                # format, build, unit tests, lint, types, web tests, web build, secret scan
npm run test:integration:api # real PostgreSQL via Testcontainers
npm run coverage:api         # Domain ≥ 90 % line+branch, Domain+Application ≥ 85 %
npm run coverage:web         # utility/state logic ≥ 80 %
npm run test:e2e             # Playwright + axe against the Compose stack on :8080
```

Test inventory at handoff: 91 domain tests (fixtures shared with the TypeScript validator,
FsCheck properties, an independent re-checker for every optimizer candidate), 15 application tests,
30 API integration tests (migrations, guest/user isolation, CSRF, cookie policy, lockout, rate
limits, job lifecycle, SignalR, revisions, shares, import rollback, log redaction), 86 Vitest tests,
13 Playwright journeys (guest happy path incl. full sequence animation, impossible items,
cancel/retry, refresh, claim, two-user isolation, expired/revoked shares, forced 2D + reduced
motion, a Chromium launched without WebGL, mobile checklist) with axe scans on every primary page.

## Limitations (V1)

- Items are rigid rectangular boxes; irregular objects are planned by their bounding box (the UI
  says so). No friction, straps, deformation, axle loads or legal payload compliance — this is a
  planning aid, not load engineering.
- The optimizer is a heuristic. It is deterministic and explainable, not globally optimal.
- Manual editing moves and rotates items the optimizer placed; it does not yet place items the
  optimizer left out.
- One background worker per API process; not designed for multiple replicas.
- No email: no account confirmation or password reset (password change only). Guests are fully
  functional.
- No offline mode or service worker; an online/offline banner is shown instead.
- The Production Compose stack is served over plain HTTP on `localhost` (a secure context); any other
  host name needs TLS in front of nginx for the `Secure` cookies.

## Roadmap (not implemented)

Placing unplaced items manually · multiple cargo spaces per project · service-worker cache for the
selected plan · separate worker process · email delivery for account recovery · more presets and
localisation.

## License

MIT — see [LICENSE](LICENSE).

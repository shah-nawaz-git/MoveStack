# API

REST + JSON under `/api`, same origin as the browser app. Errors are RFC 9457 Problem Details
(`application/problem+json`) with `type`, `title`, `status`, `traceId`, and `errors` (field-keyed)
for validation. Problem types: `…/problems/{not-found|validation|conflict|antiforgery|unauthorized|rate-limited|invalid-layout|internal-error}`.

Conventions: UUIDs everywhere; measurements in as `{ value, unit }` (`mm|cm|m|in|ft_in`, `g|kg|lb`)
and out as canonical integers (`widthMm`, `weightG`); timestamps UTC ISO-8601; enums camelCase
strings; all unsafe methods need the `X-CSRF-TOKEN` header; ownership failures are 404.

## OpenAPI

The document is generated at build time into `apps/api/MoveStack.Api/openapi/v1.json`
(`Microsoft.Extensions.ApiDescription.Server`; `npm run openapi:generate`) and served at
`/openapi/v1.json` in the Development environment only. The web client's path/request types are
generated from it with `npm run api:types` (`apps/web/src/api/schema.d.ts`); CI fails if either
file drifts. Response bodies are typed by hand in `apps/web/src/api/types.ts`, mirroring the C#
records in `MoveStack.Application`.

## Endpoints

### Session and account
| Method | Path | Notes |
| --- | --- | --- |
| GET | `/api/antiforgery/token` | Sets `ms_csrf`, returns `{ token }`. |
| GET | `/api/session` | `{ kind: anonymous\|guest\|user, user?, guest?: { expiresAt }, csrfToken }`. |
| POST | `/api/session/guest` | Creates the guest session if needed (idempotent). |
| POST | `/api/account/register` | `{ email, password }` → 201, signs in. Rate limit `auth`. |
| POST | `/api/account/login` | → 200 / 401 generic. Rate limit `auth`. |
| POST | `/api/account/logout` | → 204 |
| POST | `/api/account/password` | `{ currentPassword, newPassword }` |
| POST | `/api/account/claim-guest-projects` | → `{ claimed }`, idempotent. |
| DELETE | `/api/account` | Deletes user and all owned data. |

### Presets, projects, items
| Method | Path | Notes |
| --- | --- | --- |
| GET | `/api/presets` | Anonymous, cacheable 1 h. `{ disclaimer, cargoSpaces[], items[] }` |
| GET | `/api/projects?page&pageSize` | Paged summaries (pageSize 1–50). |
| POST | `/api/projects` | Creates a project (and a guest session when anonymous). |
| GET | `/api/projects/{id}` | Detail incl. `cargoSpace`, `itemTypes`, `selectedPlanId`, `latestJob`, `version`. |
| PATCH | `/api/projects/{id}` | `{ expectedVersion, name?, note?, preferredUnits? }` → 409 on stale. |
| PUT | `/api/projects/{id}/cargo-space` | `{ expectedVersion, … }` |
| DELETE | `/api/projects/{id}` | |
| POST | `/api/projects/{id}/duplicate` | Copies space and items, not plans. |
| POST | `/api/projects/{id}/items` | `{ expectedVersion, label, color, width, height, depth, weight, quantity, flags…, unloadPriority, notes? }` → 201 detail |
| POST | `/api/projects/{id}/items/bulk` | `{ expectedVersion, items[] }` all-or-nothing |
| PUT | `/api/projects/{id}/items/{itemId}` | |
| DELETE | `/api/projects/{id}/items/{itemId}?expectedVersion=` | |
| GET | `/api/projects/{id}/expansion` | Instance preview, totals, oversized items. |

### Planning
| Method | Path | Notes |
| --- | --- | --- |
| POST | `/api/projects/{id}/optimizations` | `{ seed?, force? }` → 202 new job / 200 existing job with the same fingerprint. Rate limit `optimize`. |
| GET | `/api/projects/{id}/optimizations` | Last 10 jobs with candidate summaries. |
| GET | `/api/optimizations/{id}` | Job status, stage, progress, error code/detail, candidates. |
| POST | `/api/optimizations/{id}/cancel` | Queued → cancelled immediately; running → cooperative cancel. |
| GET | `/api/plans/{id}` | Self-contained plan: space, placements with extents/support/sequence, loading order, score, warnings, unplaced. |
| POST | `/api/plans/{id}/validate` | `{ placements[] }` → `{ isValid, issues[] }` |
| PUT | `/api/plans/{id}/placements` | `{ expectedVersion, placements[] }` → 200 plan / 422 issues / 409 conflict |
| POST | `/api/plans/{id}/reset` | `{ expectedVersion }` restores generated placements. |
| PUT | `/api/projects/{id}/selected-plan` | `{ expectedVersion, planId }` |
| GET / PUT | `/api/plans/{id}/progress` | `{ loadedInstanceIds[] }` |
| WS | `/hubs/optimization` | SignalR; `JoinJob(jobId)`; events `progress`, `completed`. |

### Sharing and transfer
| Method | Path | Notes |
| --- | --- | --- |
| POST | `/api/projects/{id}/shares` | `{ planId?, expiresInDays: 1\|7\|30 }` → 201 with the token (shown once). |
| GET | `/api/projects/{id}/shares` | Prefix, expiry, revocation; never the token. |
| DELETE | `/api/projects/{id}/shares/{shareId}` | Revoke. |
| GET | `/api/share/{token}` | Anonymous, rate limit `share-resolve`, `noindex`. 404 for unknown/expired/revoked. |
| GET | `/api/projects/{id}/export` | `movestack.export/1` JSON download. |
| POST | `/api/projects/import` | `{ document, name? }` ≤ 512 KiB, transactional. Rate limit `import`. |
| POST | `/api/projects/demo` | Seeds the "Studio apartment into a medium van" example and queues a job (when `MoveStack:SeedDemo`). |

### Health
`GET /health/live` (process) and `GET /health/ready` (PostgreSQL).

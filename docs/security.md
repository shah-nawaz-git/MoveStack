# Security

## Threat model (V1)

Assets: a user's projects, plans and checklists; account credentials; share tokens.
Adversaries: another user or guest guessing identifiers; a CSRF attacker; a stranger with an
expired/revoked share link; someone importing a hostile file; an attacker reading logs.
Out of scope: a compromised host or database, and physical/engineering load safety.

## Authentication

* ASP.NET Core Identity with the same-origin cookie `ms_auth`: `HttpOnly`, `SameSite=Lax`,
  `Secure` outside the Development environment, 14-day sliding expiry. Unauthenticated API calls get
  401/403 JSON, never redirects.
* Passwords: minimum 10 characters, no composition rules, Identity's PBKDF2 hashing, lockout after
  5 failures for 5 minutes. Login and registration return generic messages ("Invalid email or
  password."; duplicate registration → "Registration could not be completed with these details.").
* No email provider exists, so there is no email confirmation or password reset. Signed-in users can
  change their password; this limitation is stated in the UI.
* Guests: cookie `ms_guest` (32 random bytes, base64url), same flags, 30-day sliding expiry. Only the
  SHA-256 hash is stored. Expired sessions and their projects are purged hourly.
* Localhost: in Development the cookies are `SameAsRequest`; the Compose stack runs in Production
  mode with `Secure` cookies and is served over `http://localhost:8080`, which browsers treat as a
  secure context. Serving the Production stack over plain HTTP on any other host name will not set
  cookies — put it behind TLS.

## CSRF

Double-submit antiforgery: `GET /api/antiforgery/token` (or `/api/session`) issues the `ms_csrf`
cookie and a request token the SPA sends as `X-CSRF-TOKEN`. `AntiforgeryValidationMiddleware`
validates every `POST/PUT/PATCH/DELETE` under `/api`, including login and register (login CSRF is
in scope). The SignalR negotiate under `/hubs` is exempt: same-origin, read-only, and the hub
re-checks ownership before joining a group. Tokens are bound to the principal, so the client
refreshes its token after any identity change and retries once on an antiforgery 400. Nothing is
stored in `localStorage` except display preferences.

## Authorization and isolation

Every read or write of private data goes through `OwnedBy(owner)`; plans, jobs, progress and share
management join to the owned project. Ownership failures are **404** so a guessed id confirms
nothing. Covered by integration tests (`AccountTests`, `ProjectTests`, `ItemApiTests`,
`PlanningTests.PlanningEndpointsCannotBeCrossedByOtherOwners`) and the Playwright isolation spec.
Identifiers are random UUIDv7 values generated server-side.

## Share links

`POST /api/projects/{id}/shares` creates a 32-byte random token shown exactly once; the database
holds its SHA-256 hash and a 6-character prefix for listing. Expiry is 1, 7 or 30 days (default 7)
and links can be revoked. `GET /api/share/{token}` is anonymous, rate-limited (30/min/IP), sends
`X-Robots-Tag: noindex` and `Cache-Control: no-store`, and returns the same generic 404 for unknown,
expired and revoked tokens. The response contains only the project name, cargo space, the selected
plan and its item instances — no notes, emails, project/job identifiers or other projects.

## Input validation and imports

All measurements, enums, strings, colours and pagination are validated with FluentValidation and
strict JSON number handling (NaN/Infinity/overflow → 400). Request bodies are limited to 1 MiB;
imports to 512 KiB (checked on `Content-Length` and the buffered body). Import deserialises a fixed
record schema (`movestack.export/1`) — never arbitrary types — validates every item and the optional
plan with the real validators, and writes in one transaction; failures leave no partial project.
User text is rendered as text by React; no HTML is interpreted.

## Rate limiting

Fixed windows per client IP: `auth` 10/min, `share-resolve` 30/min, `import` 5/min (also covers the
demo endpoint), `optimize` 12/min. Rejections are 429 Problem Details. Behind the Compose nginx the
API trusts `X-Forwarded-For` (`MoveStack:TrustForwardedHeaders=true`, isolated internal network);
the default is `false` so a directly exposed API never trusts spoofable headers.

## Headers and transport

On every response (API and nginx): `Content-Security-Policy: default-src 'self'; script-src 'self';
style-src 'self'; img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; worker-src 'self'
blob:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'`, `X-Content-Type-Options: nosniff`,
`Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy: camera=(), microphone=(),
geolocation=()`. No `unsafe-inline`/`unsafe-eval`: Vite emits external scripts and stylesheets, and
Three.js/React Three Fiber need neither. nginx hides the API's duplicate header copies on proxied
routes. CORS is not enabled — the app is same-origin.

## Logging

Serilog JSON to stdout with a correlation id (`X-Correlation-ID`, echoed or generated). Request
logging records method, path, status and duration. Passwords, cookie values, CSRF tokens, share
tokens, import bodies and item notes are never logged (asserted by
`AccountTests.AuthenticationLogsNeverContainPasswordsOrCookieValues`). Unhandled exceptions become
sanitized Problem Details; details are included only in Development.

## Development endpoints

OpenAPI (`/openapi/v1.json`) is mapped only in Development. A deliberately throwing endpoint exists
only in the `Testing` environment used by the integration tests. There is no Swagger UI.

## Containers

Pinned image tags, multi-stage builds, non-root runtime users (`app` for the API, nginx-unprivileged
for web), `.dockerignore` excluding `.env`, build output and test results, internal-only database
network, single published port. `dotnet list package --vulnerable --include-transitive` and
`npm audit --audit-level=high` run in CI and were clean at handoff.

## Residual risks

* Single-process worker and in-memory rate limiter: not suitable for multiple API replicas.
* No email means no account recovery: a forgotten password loses the account (projects can still
  be exported as JSON while signed in).
* Share links are bearer tokens; anyone who receives the URL can view the plan until it expires or
  is revoked.
* `localhost` Production deployment relies on the browser's secure-context exception; any other
  host needs TLS termination in front of nginx.

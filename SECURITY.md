# Security policy

MoveStack is a self-hosted portfolio application. There is no bug bounty and no dedicated security
contact address at this time.

## Reporting

If you find a vulnerability, please open a **private** security advisory on the repository
(GitHub → Security → Report a vulnerability) rather than a public issue, and include reproduction
steps and the affected version or commit. Please do not include real user data in reports.

## Scope

In scope: the API (`apps/api`), the web application (`apps/web`), the Compose deployment and the
documented security controls in `docs/security.md` (authentication, CSRF, authorization isolation,
share tokens, imports, rate limiting, headers, logging).

Out of scope: denial of service against a local single-process deployment, issues that require a
compromised host or database, and the physical safety of any real load planned with the tool —
MoveStack is a planning aid, not a load-engineering product.

## Supported versions

Only the latest commit on the default branch is supported.

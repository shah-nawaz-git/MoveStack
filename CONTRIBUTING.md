# Contributing

Thanks for looking at MoveStack. It is a portfolio project, but it is built and tested like a
production codebase, and contributions are held to the same bar.

## Ground rules

- Read `docs/design-decisions.md` first; it is the source of truth for units, geometry, the
  optimizer, ownership and security. Change the document in the same change if you change a rule.
- Keep the domain pure: `MoveStack.Domain` has no package references and no I/O.
- Every repository query that touches private data goes through `OwnedBy(owner)`.
- Measurements are integer millimetres and grams everywhere except at the API boundary.
- No telemetry, analytics, AI features or external runtime services.
- Pin dependency versions; prefer releases that are at least a week old; no previews.

## Workflow

1. `npm run install:all`
2. Make the change with tests in the same slice (domain tests for geometry/optimizer, integration
   tests for API behaviour, Vitest for client logic, Playwright for user journeys).
3. `npm run check` must pass, plus `npm run test:integration:api` when the API changed and
   `npm run test:e2e` against the Compose stack when the UI changed.
4. Regenerate `openapi/v1.json` (`npm run openapi:generate`) and `schema.d.ts` (`npm run api:types`)
   when endpoints change; CI diffs both.
5. Add a migration for schema changes and check it in.

## Style

- C#: `dotnet format`, nullable enabled, warnings are errors, analyzers at `latest-recommended`.
- TypeScript: strict, `noUncheckedIndexedAccess`, `exactOptionalPropertyTypes`; Prettier; ESLint
  with react-hooks and jsx-a11y.
- Plain-language UI text; every control labelled; no colour-only states.

## Tests we do not want

Snapshot tests of markup, tests that only assert a mock's return value, and tests that prove a
validator by calling the same validator. Re-verify placements independently (see
`IndependentChecker` in the domain tests).

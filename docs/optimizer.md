# Optimizer

MoveStack's planner is a deterministic, bounded, explainable heuristic for packing rectangular
items into a rectangular cargo space. It lives in `apps/api/MoveStack.Domain/Packing` and has no
package dependencies, so it can be tested exhaustively without a database or a browser.

It is **not** a globally optimal solver. Three-dimensional bin packing is NP-hard; MoveStack
trades optimality for speed, determinism and layouts that a person can understand and load.

## Inputs

* `CargoSpaceSpec` — interior width/height/depth, door width/height (door is always the +Z face),
  optional payload. Integer millimetres and grams.
* `ItemTypeSpec[]` — label, colour, dimensions, weight, quantity, `mustStayUpright`, `fragile`,
  `canHaveItemsOnTop`, optional `maxSupportedLoadG`, `unloadPriority`.
* `seed` — a user-visible 32-bit integer (default 1).

Quantities are expanded by `InstanceExpansion` into stable instance ids
`"{itemTypeId:N}-{index:D3}"`, with item types processed in ascending id order. The same ids are
used by the API's expansion preview, the plans, the checklist and the share view.

### Input validation (`invalid_input`)

No item types; any dimension/weight/quantity ≤ 0; door larger than the interior; more than 100
expanded instances; any dimension above 30 000 mm. The API validates these earlier (400), so a job
only ever fails this way if data was tampered with.

## Algorithm `ep-v1`

Twelve attempts = six orderings × two extreme-point selection rules.

| Ordering | Key |
| --- | --- |
| `volume-desc` | volume |
| `largest-face-desc` | max(w·h, w·d, h·d) |
| `longest-edge-desc` | max(w, h, d) |
| `weight-desc` | weight |
| `constraints-desc` | count of upright/fragile/no-top/load-limit, then volume |
| `priority-then-volume` | NeedLast → Normal → NeedFirst, then volume |

All sorts are stable; before each attempt the instance list is shuffled once with
`System.Random(seed)` so that equal keys get a deterministic, seed-dependent order.

| Selection rule | Extreme points are tried in order of |
| --- | --- |
| `floor-first` | (y, z, x) — fill the floor, then stack |
| `back-first` | (z, y, x) — fill from the back wall towards the door |

For every instance in order, for every extreme point in rule order, for every valid rotation
(`Rotations.Valid`: upright items keep only rotations 0 and 1; identical extents are
de-duplicated), the placement is accepted if all of the following hold:

1. inside the interior;
2. rotated width ≤ door width and rotated height ≤ door height;
3. no open-interval intersection with any placed box (face contact is fine);
4. if above the floor: every supporter under it allows stacking (not `fragile`, has
   `canHaveItemsOnTop`) and the supported footprint area is **≥ 70 %**;
5. attributing the item's weight (plus everything it already carries) to each direct supporter and
   recursively upwards does not exceed any `maxSupportedLoadG`;
6. placed weight + item weight ≤ payload.

The first feasible point wins. After a placement the three positive corners of the new box are
added as extreme points, each also projected (Crainic-style) along the negative axes onto the
nearest placed face or wall. Points inside placed boxes, duplicates and out-of-bounds points are
discarded; the set is truncated to 4 000 points using the active selection order.

### Unplaced reasons

When no point/rotation works the instance is recorded with the first applicable reason:

`exceeds_interior` → `exceeds_door` → `payload_exceeded` → `no_valid_support` → `supported_load_exceeded` → `no_free_region`,
each with a plain-language message that includes the limiting numbers, for example
*"Wardrobe is 2 200 mm tall but the space is 1 700 mm high."*

### Verification of every candidate

Each completed attempt is re-validated by `LayoutValidator.Validate` (the same validator the API
uses for manual edits) and its loading order is computed by `LoadingSequence.Compute`. An attempt
that fails validation or has a dependency cycle is discarded and counted in
`OptimizationResult.DiscardedAttempts` — never silently repaired. The test suite additionally
re-checks every emitted candidate with independent arithmetic (`IndependentChecker`).

## Scoring

Every candidate gets a `ScoreBreakdown` with components in [0, 1]:

| Component | Weight | Meaning |
| --- | --- | --- |
| `placedRatio` | 0.40 | placed / total instances |
| `volumeUtilization` | 0.15 (0.20 without payload) | placed volume / interior volume |
| `payloadUtilization` | 0.05 (0 without payload) | placed weight / payload |
| `balance` | 0.10 | 1 − normalised horizontal centre-of-mass offset |
| `stability` | 0.10 | mean support ratio (floor = 1) |
| `accessibility` | 0.15 | share of NeedFirst items not blocked towards the door and NeedLast items not blocking others |
| `compactness` | 0.05 | placed volume / bounding box of all placements |

`total = Σ weight × component`, rounded to four decimals.

**Ranking:** placed count ↓, then total ↓, then fewer warnings, then attempt index ↑. A layout
with higher utilisation can therefore never outrank one that places more items. Candidates with
identical placement sets are de-duplicated and at most **5** are kept.

### Warnings

`need_first_blocked`, `need_last_blocking`, `heavy_above` (item heavier than a direct supporter),
`low_support` (70–84 % supported), `payload_near_limit` (≥ 90 %), `tall_stack` (above 85 % of the
height). Each candidate also carries a one- or two-sentence `summary`, e.g. *"Fits every item using
51% of the space but places 1 'Need first' item behind others."*

## Loading sequence

Edges: supporter → supported; and B → A when B is entirely behind A (`B.z1 ≤ A.z0`) and their XY
projections overlap. A deterministic Kahn topological sort picks the ready item with the smallest
(z, y, x, id). Geometric edges cannot cycle in a valid non-overlapping layout; cycle detection
remains and fails the plan with `sequence_cycle` rather than inventing an order. The 3D animation
and the checklist replay this persisted order; nothing is recomputed on the client.

## Bounds and determinism

* Wall-clock budget: 10 s per job (`MoveStack:OptimizerTimeBudgetSeconds`, clamped 1–60).
  Expiry before any attempt completes → `time_budget_exceeded`; afterwards the finished attempts
  are returned with `Truncated = true`.
* Cancellation token checked between placements and attempts.
* ≤ 100 instances, ≤ 4 000 extreme points, ≤ 12 attempts, ≤ 5 persisted candidates, ≤ 20
  progress callbacks.
* `Fingerprint.Compute` = SHA-256 of the canonical input (sorted item types, all fields, algorithm
  version, seed). Identical input + seed + version ⇒ identical `OptimizationResult` (byte-for-byte
  except elapsed time). Jobs with an existing queued/running/succeeded fingerprint are reused
  unless `force` is set.

## Complexity

Per attempt O(n · p · r · n) in the worst case (n instances, p extreme points, r ≤ 6 rotations,
overlap checks against n placed boxes), bounded by the caps above. Measured figures — placed
ratio, volume and payload utilisation, candidates, wall-clock and a determinism check across seven
preset-built scenarios plus a seed sweep — are in [benchmarks.md](benchmarks.md), generated by
`tools/MoveStack.Bench` (`dotnet run --project tools/MoveStack.Bench -c Release -- --write docs/benchmarks.md`).

## Simplifications (deliberate)

No friction, straps, deformation or axle loads. Items are rigid boxes. Support is purely
geometric (top face touching bottom face). The result is a practical planning aid, not an
engineering load calculation.

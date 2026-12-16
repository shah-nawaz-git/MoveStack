# Geometry and units

## Canonical units

| Quantity | Stored as | API transport |
| --- | --- | --- |
| Length | integer millimetres (`int`) | `{ "value": 45.5, "unit": "cm" }` in, canonical `widthMm` etc. out |
| Mass | integer grams (`int`) | `{ "value": 12, "unit": "kg" }` in, canonical `weightG` etc. out |

Accepted units: `mm`, `cm`, `m`, `in`, `ft_in` (value = total inches) and `g`, `kg`, `lb`.
Conversion happens **once**, at the API boundary (`UnitConversion`), with `decimal` arithmetic and
`MidpointRounding.AwayFromZero`; constants are exact (1 in = 25.4 mm, 1 lb = 453.59237 g). The
browser mirrors this in `apps/web/src/units` using integer/BigInt arithmetic on the typed decimal
string, so `0.3 m` becomes exactly `300` and never `299`. The client formats canonical values for
display and re-formats when the unit system changes; it never feeds a displayed value back as the
source of truth, so toggling units cannot accumulate rounding error (tested with a full 1…10 000 mm
round-trip).

Limits (inclusive): item dimensions 10–10 000 mm; cargo dimensions 100–30 000 mm; item mass
1 g–2 t; payload 1 kg–100 t; max supported load 1 g–2 t; quantity 1–100; ≤ 100 expanded instances
and ≤ 100 item types per project. NaN, ±∞, negative, zero, out-of-range and overflow values are
rejected with 400 Problem Details naming the field; JSON number handling is strict.

## Coordinate system

Right-handed, Y-up, origin at the interior **back-left floor corner** as seen from the door.

* `x` runs across the width `0..W` (left → right),
* `y` runs up `0..H`,
* `z` runs from the back wall `0` towards the door at `z = D`.

The door is always the `+Z` face, centred horizontally, standing on the floor
(`doorWidthMm × doorHeightMm`, each ≤ the interior). "Behind" means smaller `z`; "near the door"
means larger `z`. The 3D scene uses the same axes scaled to metres; the 2D top view draws `x`
rightwards and `z` downwards with the door at the bottom edge; the side view draws `z` rightwards
with the door on the right.

A placement is `{ instanceId, x, y, z, rotation }` where `(x, y, z)` is the minimum corner.

## Rotations

| rotation | extent x | extent y | extent z |
| --- | --- | --- | --- |
| 0 | w | h | d |
| 1 | d | h | w |
| 2 | w | d | h |
| 3 | h | d | w |
| 4 | d | w | h |
| 5 | h | w | d |

Rotations 0 and 1 keep the item's own height axis vertical and are the only ones allowed when
`mustStayUpright` is true. Rotations that produce identical extents are de-duplicated (lowest
index kept), so a cube has one valid rotation and a square-faced box has three.

## Tolerances and rules

* All comparisons are on integers; the overlap tolerance is therefore **0 mm**. Two boxes overlap
  only when their open intervals intersect on all three axes — exact face contact is allowed.
* Door feasibility: rotated extent x ≤ door width and rotated extent y ≤ door height.
* Support: a placement with `y > 0` rests on the placed boxes whose top face is at exactly `y` and
  whose XZ projection overlaps it. Supporters that are `fragile` or have `canHaveItemsOnTop = false`
  contribute nothing and make the placement invalid (`RestsOnNonStackable`). The supported area
  must be at least **70 %** of the footprint (`Unsupported` otherwise); the floor counts as 100 %.
* Load: the full weight of an item plus everything it carries is attributed to **each** direct
  supporter, recursively downwards (conservative). `maxSupportedLoadG` bounds the carried load.
* Payload: Σ placed weight ≤ `maxPayloadG` when set.
* The editor snaps to a 10 mm grid, clamps inside the interior and, when dragging, drops the item
  onto the highest supporting face beneath its footprint. Validation still runs on the result.

## Validation order and messages

`LayoutValidator.Validate` collects every issue in this order: `UnknownInstance`, `DuplicateInstance`,
`InvalidRotation`, `UprightViolated`, `OutsideInterior`, `ExceedsDoor`, `Overlap`, `RestsOnNonStackable`,
`Unsupported`, `SupportedLoadExceeded`, `PayloadExceeded`. Messages are plain language with item
labels and millimetres ("Desk sticks out of the right wall by 120 mm.", "TV must stay upright.").
`FirstIssueFor(instanceId)` is what the editor shows as "the first useful reason".

The browser validator (`apps/web/src/geometry`) implements the same rules and is tested against the
same fixture file as the C# validator (`tests/fixtures/geometry-cases.json`, 45 cases), so the two
cannot drift unnoticed. The server's verdict is authoritative on save.

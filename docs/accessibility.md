# Accessibility

## Principles

* Every capability has a non-3D path. WebGL is an enhancement loaded lazily; the app never blocks on it.
* Colour is never the only signal: selection uses an outline **and** the inspector heading;
  validity uses a dashed red outline **and** an alert; status badges carry text.
* Reduced motion is honoured from the OS (`prefers-reduced-motion`) and from Settings
  (`data-motion="reduced"`); it disables CSS transitions, the landing animation (replaced by a static
  SVG composition), item drop-in tweens in 3D and camera damping, and lengthens sequence steps.

## Keyboard operation

| Context | Keys |
| --- | --- |
| Everywhere | `Tab` order follows the visual order; visible 2 px cyan focus ring; skip link to `#main`. |
| Wizard | `Enter` in the custom item form adds the item and returns focus to the name field; step changes move focus to the step heading. |
| Dialogs | Radix focus trap, `Esc` closes, focus returns to the opener (asserted by the Playwright `dialogs trap focus and return it` test). |
| 3D workspace | Select items from the "As text" ordered list or the 2D view (`Enter`/`Space`); arrows move 1 cm (`Shift` = 10 cm), `PgUp`/`PgDn` raise/lower, `R` rotates, `Ctrl+Z`/`Ctrl+Shift+Z` undo/redo, `Esc` deselects. The inspector offers the same actions as labelled buttons. |
| Sequence player | Buttons for restart/previous/play/next, a speed `<select>` and a range slider with `aria-valuetext`. |
| Loading day | 48 px touch targets, previous/next/loaded buttons, filter group, list of steps as buttons. |

## 2D and textual alternatives

* `PlanScene2D` renders orthographic top and side views as SVG with focusable, labelled boxes
  (`role="button"` when interactive, `role="img"` in print) and a door marker.
* `PlanTextual` lists the loading sequence as ordered text: where each item sits relative to the
  back wall, left wall and door, its footprint, height, weight and handling flags. It is always in
  the DOM (visually hidden when collapsed) so screen readers get the full plan; `aria-current="step"`
  marks the current step while the sequence plays.
* The print page uses the SVG views plus a table with a tick column.
* `?renderer=2d` on any plan page forces the 2D path; Settings can make it permanent. When WebGL is
  missing the fallback is automatic with an explanatory message.

## Announcements

Toasts live in an `aria-live="polite"` region (errors use `role="alert"`); job progress is an
`aria-live` section with a `role="meter"`; the inspector's validity message is an alert/status; the
checklist's step heading and progress counter are live regions.

## Forms

Every control has a visible `<label>` (or `aria-label` for icon buttons and unit selectors), hints and
errors are linked with `aria-describedby`, invalid fields set `aria-invalid`, required fields are
marked. Error messages are field-specific ("Between 1 cm and 10 m.").

## Contrast

Dark theme: text `#e8eaed`/muted `#a3aab4`/faint `#8b929c` on `#15181d` (≥ 4.5:1); light theme uses
accent `#047a90` with white on-accent text. axe-core (`wcag2a/aa`, `wcag21a/aa`) runs on landing,
wizard, projects, account, settings (dark and light), items, plans, editor (2D), loading day and
print pages in the Playwright suite with zero serious/critical violations.

## Tested limitations

* The 3D canvas itself is not operable by keyboard or screen reader; the text list and 2D view are
  the accessible equivalents, and every editing action is reachable without the canvas.
* Dragging in 3D has no keyboard equivalent other than the nudge keys (1 cm / 10 cm steps).
* Automated axe results are not a substitute for assistive-technology testing; the suite covers the
  checks listed above plus manual keyboard verification of focus order, dialog trapping and the
  textual plan in Chromium.

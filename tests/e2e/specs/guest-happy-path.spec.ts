import { expect, test, type Page } from "@playwright/test";
import { api, waitForJob } from "./helpers";

interface PlacedInstance {
  instanceId: string;
  itemTypeId: string;
  label: string;
  index: number;
  x: number;
  y: number;
  z: number;
  rotation: number;
  extentX: number;
  extentY: number;
  extentZ: number;
  supportedBy: string[];
}

interface PlanResponse {
  id: string;
  version: number;
  isManuallyEdited: boolean;
  placements: PlacedInstance[];
  space: { widthMm: number; depthMm: number };
}

const NUDGE_MM = 10;
const nudges = [
  { axis: "z", direction: 1, button: "Move towards the door" },
  { axis: "x", direction: 1, button: "Move right" },
  { axis: "x", direction: -1, button: "Move left" },
  { axis: "z", direction: -1, button: "Move towards the back" },
] as const;

/** Same display label the plan views use: "#n" only when the type has several instances. */
function displayLabel(plan: PlanResponse, item: PlacedInstance) {
  const siblings = plan.placements.filter(
    (other) => other.itemTypeId === item.itemTypeId,
  ).length;
  return siblings > 1 ? `${item.label} #${item.index}` : item.label;
}

/** Metric formatting used by the inspector (mirrors formatLength in apps/web). */
function metric(mm: number) {
  const trim = (text: string) =>
    text.includes(".") ? text.replace(/0+$/, "").replace(/\.$/, "") : text;
  return mm >= 1000
    ? `${trim((mm / 1000).toFixed(2))} m`
    : `${trim((mm / 10).toFixed(1))} cm`;
}

/**
 * Finds a floor item that carries nothing and a 1 cm nudge that keeps it inside the interior
 * without touching any other box. Purely geometric, so the move is valid by construction and
 * the saved coordinates are known in advance.
 */
function findFreeNudge(plan: PlanResponse) {
  const supporting = new Set(plan.placements.flatMap((p) => p.supportedBy));
  for (const item of plan.placements) {
    if (item.y !== 0 || supporting.has(item.instanceId)) continue;
    for (const nudge of nudges) {
      const target = {
        x: item.x + (nudge.axis === "x" ? nudge.direction * NUDGE_MM : 0),
        y: item.y,
        z: item.z + (nudge.axis === "z" ? nudge.direction * NUDGE_MM : 0),
        rotation: item.rotation,
      };
      const inside =
        target.x >= 0 &&
        target.z >= 0 &&
        target.x + item.extentX <= plan.space.widthMm &&
        target.z + item.extentZ <= plan.space.depthMm;
      if (!inside) continue;
      const clear = plan.placements.every(
        (other) =>
          other.instanceId === item.instanceId ||
          target.x >= other.x + other.extentX ||
          target.x + item.extentX <= other.x ||
          target.y >= other.y + other.extentY ||
          target.y + item.extentY <= other.y ||
          target.z >= other.z + other.extentZ ||
          target.z + item.extentZ <= other.z,
      );
      if (clear) return { item, nudge, target };
    }
  }
  return null;
}

async function selectInTextList(page: Page, label: string) {
  await page.getByRole("button", { name: "As text" }).click();
  await page
    .locator("#plan-text")
    .getByRole("button", { name: label, exact: true })
    .click();
  await expect(
    page.getByRole("complementary", { name: `Selected item: ${label}` }),
  ).toBeVisible();
}

test.describe("guest happy path", () => {
  test("landing → wizard → plans → 3D edit → save → share → checklist", async ({
    page,
  }) => {
    await page.goto("/");
    await expect(page.getByRole("heading", { level: 1 })).toContainText(
      "Know how it all fits",
    );
    await page
      .getByRole("link", { name: /start planning — no account needed/i })
      .click();

    // Step 1: pick a preset van (guest session is created implicitly when the project is created).
    await expect(
      page.getByRole("heading", { level: 1, name: "Your space" }),
    ).toBeVisible();
    await page.getByRole("radio", { name: /Medium panel van/ }).click();
    await page
      .getByRole("button", { name: /Create project and continue/ })
      .click();

    // Step 2: add presets, including a fragile upright TV and a non-stackable mattress.
    await expect(
      page.getByRole("heading", { level: 1, name: "Add items" }),
    ).toBeVisible();
    await page.getByRole("button", { name: /^Add Medium box/ }).click();
    await expect(
      page.getByRole("button", { name: /^Add Medium box.*1 added/ }),
    ).toBeVisible();
    await page.getByRole("button", { name: /^Add Medium box/ }).click();
    await expect(
      page.getByRole("button", { name: /^Add Medium box.*2 added/ }),
    ).toBeVisible();
    await page.getByRole("button", { name: /^Add Large box/ }).click();
    await page.getByRole("button", { name: /^Add Desk/ }).click();
    await page.getByRole("button", { name: /^Add Television 55/ }).click();
    await page.getByRole("button", { name: /^Add Double mattress/ }).click();
    await page.getByRole("button", { name: /^Add Suitcase/ }).click();
    await expect(page.getByText(/7 \/ 100 items/)).toBeVisible();

    // A custom item typed by keyboard.
    await page.getByRole("button", { name: "Custom item" }).click();
    await page.getByRole("textbox", { name: "Item name" }).fill("Lamp box");
    await page.getByRole("textbox", { name: "Width", exact: true }).fill("40");
    await page.getByRole("textbox", { name: "Height", exact: true }).fill("60");
    await page.getByRole("textbox", { name: "Depth", exact: true }).fill("40");
    await page.getByRole("textbox", { name: "Weight (each)" }).fill("5");
    await page.getByRole("textbox", { name: "Weight (each)" }).press("Enter");
    await expect(page.getByText(/8 \/ 100 items/)).toBeVisible();
    await expect(
      page.getByRole("textbox", { name: "Item name" }),
    ).toBeFocused();

    // Step 3: handling rules are visible; step 4 generates.
    await page.getByRole("button", { name: "Continue" }).click();
    await expect(
      page.getByRole("heading", { level: 1, name: "Handling rules" }),
    ).toBeVisible();
    await expect(
      page.getByText("Fragile", { exact: true }).first(),
    ).toBeVisible();
    await page.getByRole("button", { name: "Continue" }).click();
    await expect(
      page.getByRole("heading", { level: 1, name: "Generate" }),
    ).toBeVisible();
    await page.getByRole("button", { name: "Generate plans" }).click();

    // Progress then candidates.
    await expect(page).toHaveURL(/tab=plans/);
    const candidateHeading = page
      .getByRole("heading", { level: 3, name: /^Plan [A-E]$/ })
      .first();
    await expect(candidateHeading).toBeVisible({ timeout: 60_000 });
    const candidates = await page
      .getByRole("heading", { level: 3, name: /^Plan [A-E]$/ })
      .count();
    expect(candidates).toBeGreaterThanOrEqual(2);
    await expect(
      page.getByText(/Fits every item|Leaves \d+ item/).first(),
    ).toBeVisible();
    await page
      .getByText(/how it was rated/)
      .first()
      .click();
    await expect(
      page.getByRole("meter", { name: "Items placed" }).first(),
    ).toBeVisible();

    // Open the selected plan in the workspace, inspect, edit via keyboard, undo/redo, save.
    await page.getByRole("button", { name: "Open in 3D" }).first().click();
    await expect(page).toHaveURL(/tab=editor/);
    await expect(
      page.getByRole("group", { name: "Loading sequence" }),
    ).toBeVisible();

    // Animate the complete loading sequence at 4x: 0 → 8 items, then auto-stop.
    await page.getByRole("button", { name: "Restart sequence" }).click();
    await expect(page.getByText("Step 0 of 8")).toBeVisible();
    await page
      .getByRole("combobox", { name: "Playback speed" })
      .selectOption("4");
    await page.getByRole("button", { name: "Play sequence" }).click();
    await expect(page.getByText("Step 8 of 8")).toBeVisible({
      timeout: 20_000,
    });
    await expect(
      page.getByRole("button", { name: "Play sequence" }),
    ).toBeVisible();

    // Pick a move that is valid by construction from the persisted plan, so the save must succeed.
    const planId = page.url().match(/[?&]plan=([0-9a-f-]+)/)?.[1];
    expect(planId, "the editor URL carries the open plan id").toBeTruthy();
    const client = await api(page);
    const readPlan = async () =>
      (await (
        await client.request.get(`/api/plans/${planId}`)
      ).json()) as PlanResponse;
    const generated = await readPlan();
    expect(generated.isManuallyEdited).toBe(false);
    const free = findFreeNudge(generated);
    expect(
      free,
      "the generated layout leaves a free 1 cm nudge for some floor item",
    ).not.toBeNull();
    const { item, nudge, target } = free!;
    const label = displayLabel(generated, item);

    await selectInTextList(page, label);
    await expect(page.getByText("Placement is valid.")).toBeVisible();
    await expect(page.getByText("Generated layout")).toBeVisible();

    const undo = page.getByRole("button", { name: "Undo" });
    const save = page.getByRole("button", { name: "Save layout" });
    await expect(undo).toBeDisabled();
    await expect(save).toBeDisabled();
    await page.getByRole("button", { name: nudge.button }).click();
    await expect(page.getByText("Unsaved changes")).toBeVisible();
    await expect(page.getByText("Placement is valid.")).toBeVisible();
    await expect(undo).toBeEnabled();
    await undo.click();
    await expect(page.getByText("Generated layout")).toBeVisible();
    await page.getByRole("button", { name: "Redo" }).click();
    await expect(page.getByText("Unsaved changes")).toBeVisible();

    const positionText = `${metric(target.x)} from left · ${metric(target.z)} from back · ${metric(target.y)} up`;
    await expect(
      page.getByRole("complementary", { name: `Selected item: ${label}` }),
    ).toContainText(positionText);
    await expect(save).toBeEnabled();
    await save.click();
    await expect(page.getByText("Layout saved.")).toBeVisible();
    await expect(page.getByText("Manually edited")).toBeVisible();

    // Reload: the edited coordinates come back from the database, exactly as saved.
    await page.reload();
    await expect(page.getByText("Manually edited")).toBeVisible();
    await selectInTextList(page, label);
    await expect(
      page.getByRole("complementary", { name: `Selected item: ${label}` }),
    ).toContainText(positionText);
    await expect(
      page.getByText(`orientation ${target.rotation}`),
    ).toBeVisible();
    await expect(page.getByText("Placement is valid.")).toBeVisible();

    const persisted = await readPlan();
    expect(persisted.isManuallyEdited).toBe(true);
    expect(persisted.version).toBeGreaterThan(generated.version);
    const moved = persisted.placements.find(
      (p) => p.instanceId === item.instanceId,
    );
    expect(moved).toBeDefined();
    expect({
      x: moved!.x,
      y: moved!.y,
      z: moved!.z,
      rotation: moved!.rotation,
    }).toEqual(target);
    expect({ x: moved!.x, z: moved!.z }).not.toEqual({ x: item.x, z: item.z });
    const coordinates = (plan: PlanResponse) =>
      plan.placements
        .filter((p) => p.instanceId !== item.instanceId)
        .map(({ instanceId, x, y, z, rotation }) => ({
          instanceId,
          x,
          y,
          z,
          rotation,
        }))
        .sort((a, b) => a.instanceId.localeCompare(b.instanceId));
    expect(coordinates(persisted)).toEqual(coordinates(generated));

    // Share link.
    await page.getByRole("tab", { name: "Share" }).click();
    await page.getByRole("button", { name: "New link" }).click();
    await page.getByRole("button", { name: "Create link" }).click();
    const shareInput = page.getByRole("textbox", { name: "Share link" });
    await expect(shareInput).toHaveValue(/\/s\//);
    const shareUrl = await shareInput.inputValue();
    await page.getByRole("button", { name: "Done" }).click();

    // Fresh context: read-only shared view and checklist, no owner controls.
    const viewer = await page.context().browser()!.newContext();
    const sharedPage = await viewer.newPage();
    await sharedPage.goto(shareUrl);
    await expect(sharedPage.getByRole("heading", { level: 1 })).toContainText(
      "move",
    );
    await expect(sharedPage.getByText("Shared read-only plan")).toBeVisible();
    await expect(
      sharedPage.getByRole("button", { name: "Save layout" }),
    ).toHaveCount(0);
    await expect(sharedPage.locator('meta[name="robots"]')).toHaveAttribute(
      "content",
      /noindex/,
    );
    await sharedPage.getByRole("button", { name: "Loading checklist" }).click();
    await expect(
      sharedPage.getByRole("heading", { level: 2, name: /Step 1 of/ }),
    ).toBeVisible();
    await sharedPage
      .getByRole("button", { name: "Loaded", exact: true })
      .click();
    await expect(
      sharedPage.getByRole("heading", { level: 2, name: /Step 2 of/ }),
    ).toBeVisible();
    await viewer.close();

    // Owner checklist persists across reload.
    const projectId = page.url().match(/projects\/([0-9a-f-]+)/)?.[1];
    expect(projectId).toBeTruthy();
    await page.goto(`/projects/${projectId}/load`);
    await expect(
      page.getByRole("heading", { level: 2, name: /Step 1 of/ }),
    ).toBeVisible();
    await page.getByRole("button", { name: "Loaded", exact: true }).click();
    await expect(
      page.getByRole("heading", { level: 2, name: /Step 2 of/ }),
    ).toBeVisible();
    await page.getByRole("button", { name: "Loaded", exact: true }).click();
    await expect(page.getByText(/^2\/\d+$/)).toBeVisible();
    await page.reload();
    await expect(page.getByText(/^2\/\d+$/)).toBeVisible();

    // The job is also recoverable through REST after everything else.
    const jobs = (await (
      await client.request.get(`/api/projects/${projectId}/optimizations`)
    ).json()) as { items: { id: string }[] };
    const job = await waitForJob(client.request, jobs.items[0]!.id);
    expect(job.status).toBe("succeeded");
  });
});

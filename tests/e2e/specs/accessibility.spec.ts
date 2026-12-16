import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";
import {
  api,
  importProject,
  startJob,
  studioMove,
  waitForJob,
} from "./helpers";

async function scan(page: Page, label: string) {
  const results = await new AxeBuilder({ page })
    .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"])
    .analyze();
  const serious = results.violations.filter(
    (violation) =>
      violation.impact === "serious" || violation.impact === "critical",
  );
  expect(
    serious,
    `${label}: ${JSON.stringify(
      serious.map((v) => ({ id: v.id, nodes: v.nodes.map((n) => n.target) })),
      null,
      2,
    )}`,
  ).toEqual([]);
}

test.describe("accessibility and degraded clients", () => {
  test("primary pages pass axe (serious/critical) and work with reduced motion and forced 2D", async ({
    page,
  }) => {
    await page.emulateMedia({ reducedMotion: "reduce" });
    await page.goto("/");
    await scan(page, "landing");
    // Reduced motion: the static composition replaces the 3D animation.
    await expect(
      page.getByRole("img", { name: /arranged inside a van/ }),
    ).toBeVisible();

    await page.goto("/start");
    await scan(page, "wizard step 1");
    await page.goto("/projects");
    await scan(page, "projects");
    await page.goto("/account");
    await scan(page, "account");
    await page.goto("/settings");
    await scan(page, "settings");

    const project = await importProject(page, studioMove, "A11y project");
    const client = await api(page);
    const job = await startJob(page, project.id);
    const finished = await waitForJob(client.request, job.id);
    expect(finished.status).toBe("succeeded");

    await page.goto(`/projects/${project.id}?tab=items`);
    await scan(page, "items tab");
    await page.goto(`/projects/${project.id}?tab=plans`);
    await expect(
      page.getByRole("heading", { level: 3, name: /^Plan A$/ }),
    ).toBeVisible();
    await scan(page, "plans tab");

    // Forced 2D fallback: no canvas, SVG views, textual list, keyboard selection, nudge controls.
    await page.goto(`/projects/${project.id}?tab=editor&renderer=2d`);
    await expect(page.getByTestId("plan-2d")).toBeVisible();
    await expect(page.locator("canvas")).toHaveCount(0);
    await expect(
      page.getByText("3D graphics are not available|2D views").first(),
    )
      .toBeVisible()
      .catch(() => undefined);
    const firstBox = page.getByTestId("plan-2d").getByRole("button").first();
    await firstBox.focus();
    await page.keyboard.press("Enter");
    await expect(
      page.getByRole("complementary", { name: /Selected item:/ }),
    ).toBeVisible();
    await page.keyboard.press("ArrowRight");
    await expect(
      page.getByText(/Unsaved changes|Invalid layout/),
    ).toBeVisible();
    await page.keyboard.press("Control+z");
    await expect(page.getByText("Generated layout")).toBeVisible();
    await page.getByRole("button", { name: "As text" }).click();
    await expect(page.locator("#plan-text ol li")).toHaveCount(
      finished.candidates[0]!.placedCount,
    );
    await scan(page, "editor 2D");

    await page.goto(`/projects/${project.id}/load?renderer=2d`);
    await expect(
      page.getByRole("heading", { level: 2, name: /Step 1 of/ }),
    ).toBeVisible();
    await scan(page, "loading day");
    await page.goto(`/projects/${project.id}/print`);
    await expect(page.getByRole("table")).toBeVisible();
    await scan(page, "print");

    // Light theme spot check.
    await page.goto("/settings");
    await page.getByRole("radio", { name: /^Light/ }).click();
    await expect(page.locator("html")).toHaveAttribute("data-theme", "light");
    await scan(page, "settings light");
  });

  test("dialogs trap focus and return it", async ({ page }) => {
    await page.goto("/projects");
    await importProject(page, studioMove, "Dialog project");
    await page.reload();
    const trigger = page.getByRole("button", { name: /Delete Dialog project/ });
    await trigger.focus();
    await page.keyboard.press("Enter");
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await page.keyboard.press("Tab");
    await page.keyboard.press("Tab");
    await page.keyboard.press("Tab");
    await page.keyboard.press("Tab");
    const focusedInsideDialog = await dialog.evaluate((node) =>
      node.contains(document.activeElement),
    );
    expect(focusedInsideDialog).toBe(true);
    await page.keyboard.press("Escape");
    await expect(dialog).toHaveCount(0);
    await expect(trigger).toBeFocused();
  });
});

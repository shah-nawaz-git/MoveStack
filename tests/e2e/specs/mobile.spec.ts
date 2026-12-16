import { expect, test } from "@playwright/test";
import {
  api,
  importProject,
  startJob,
  studioMove,
  waitForJob,
} from "./helpers";

test.describe("mobile", () => {
  test("loading-day mode is usable on a phone and persists progress", async ({
    page,
  }) => {
    await page.goto("/projects");
    const project = await importProject(page, studioMove, "Mobile move");
    const client = await api(page);
    const job = await startJob(page, project.id);
    const finished = await waitForJob(client.request, job.id);
    expect(finished.status).toBe("succeeded");

    await page.goto(`/projects/${project.id}/load`);
    await expect(
      page.getByRole("heading", { level: 2, name: /Step 1 of 19/ }),
    ).toBeVisible();
    const loaded = page.getByRole("button", { name: "Loaded", exact: true });
    const box = await loaded.boundingBox();
    expect(box?.height ?? 0).toBeGreaterThanOrEqual(48);
    await loaded.click();
    await expect(
      page.getByRole("heading", { level: 2, name: /Step 2 of 19/ }),
    ).toBeVisible();
    await page.getByRole("button", { name: "Undo last change" }).click();
    await expect(
      page.getByRole("heading", { level: 2, name: /Step 1 of 19/ }),
    ).toBeVisible();
    await loaded.click();
    await loaded.click();
    await page.reload();
    await expect(page.getByText("2/19")).toBeVisible();
    await page.getByRole("button", { name: "Remaining" }).click();
    await expect(
      page
        .getByRole("list", { name: "All steps" })
        .or(page.locator("ol"))
        .first(),
    ).toBeVisible();
    const noHorizontalScroll = await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth + 1,
    );
    expect(noHorizontalScroll).toBe(true);
  });

  test("wizard item entry works on a phone", async ({ page }) => {
    await page.goto("/start");
    await page.getByRole("radio", { name: /Small panel van/ }).click();
    await page
      .getByRole("button", { name: /Create project and continue/ })
      .click();
    await page.getByRole("button", { name: /^Add Small box/ }).click();
    await expect(page.getByText(/1 \/ 100 items/)).toBeVisible();
    const noHorizontalScroll = await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth + 1,
    );
    expect(noHorizontalScroll).toBe(true);
  });
});

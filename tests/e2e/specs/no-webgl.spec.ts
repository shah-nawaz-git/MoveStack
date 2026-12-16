import { expect, test } from "@playwright/test";
import {
  api,
  importProject,
  startJob,
  studioMove,
  waitForJob,
} from "./helpers";

// Runs only in the `no-webgl` project, where Chromium is launched with WebGL disabled.
test("without WebGL the plan falls back to 2D automatically and stays fully usable", async ({
  page,
}) => {
  await page.goto("/projects");
  const hasWebGL = await page.evaluate(() => {
    const canvas = document.createElement("canvas");
    return Boolean(canvas.getContext("webgl2") ?? canvas.getContext("webgl"));
  });
  expect(hasWebGL).toBe(false);

  const project = await importProject(page, studioMove, "No WebGL");
  const client = await api(page);
  const job = await startJob(page, project.id);
  const finished = await waitForJob(client.request, job.id);
  expect(finished.status).toBe("succeeded");

  await page.goto(`/projects/${project.id}?tab=editor`);
  await expect(
    page.getByText(/3D graphics are not available in this browser/),
  ).toBeVisible();
  await expect(page.getByTestId("plan-2d")).toBeVisible();
  await expect(page.locator("canvas")).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Switch to 3D" })).toHaveCount(
    0,
  );

  // Sequence player and textual plan still work.
  await page.getByRole("button", { name: "Restart sequence" }).click();
  await expect(page.getByText("Step 0 of 19")).toBeVisible();
  await page.getByRole("button", { name: "Next step" }).click();
  await expect(page.getByText("Step 1 of 19")).toBeVisible();
  await page.getByRole("button", { name: "As text" }).click();
  await expect(page.locator("#plan-text ol li").first()).toHaveAttribute(
    "aria-current",
    "step",
  );

  // Editing by keyboard, saving, sharing and the checklist are unaffected.
  await page.getByRole("button", { name: "Show all" }).click();
  await page.getByTestId("plan-2d").getByRole("button").first().focus();
  await page.keyboard.press("Enter");
  await expect(
    page.getByRole("complementary", { name: /Selected item:/ }),
  ).toBeVisible();
  await page.keyboard.press("PageUp");
  await expect(page.getByText(/Unsaved changes|Invalid layout/)).toBeVisible();
  await page.keyboard.press("Control+z");
  await expect(page.getByText("Generated layout")).toBeVisible();

  await page.goto(`/projects/${project.id}/load`);
  await expect(
    page.getByRole("heading", { level: 2, name: /Step 1 of 19/ }),
  ).toBeVisible();
  await expect(page.locator("canvas")).toHaveCount(0);

  // Landing shows the static composition instead of the animation.
  await page.goto("/");
  await expect(
    page.getByRole("img", { name: /arranged inside a van/ }),
  ).toBeVisible();
});

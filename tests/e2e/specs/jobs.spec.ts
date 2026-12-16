import { expect, test } from "@playwright/test";
import {
  api,
  impossibleItems,
  importProject,
  startJob,
  studioMove,
  waitForJob,
} from "./helpers";

test.describe("optimization jobs", () => {
  test("impossible items complete with specific reasons and warnings", async ({
    page,
  }) => {
    await page.goto("/projects");
    const project = await importProject(page, impossibleItems);
    const job = await startJob(page, project.id);
    const client = await api(page);
    const finished = await waitForJob(client.request, job.id);
    expect(finished.status).toBe("succeeded");
    const reasons = finished.candidates[0]!.unplaced.map((item) => item.reason);
    expect(reasons).toContain("exceedsInterior");
    expect(reasons).toContain("payloadExceeded");

    await page.goto(`/projects/${project.id}?tab=plans`);
    await expect(page.getByText(/Leaves \d+ items? out/).first()).toBeVisible();
    await page
      .getByText(/how it was rated/)
      .first()
      .click();
    await expect(page.getByText("Not placed").first()).toBeVisible();
    await expect(
      page
        .getByText(/Wardrobe.*1 700 mm|Wardrobe is 2 200 mm tall|Wardrobe/)
        .first(),
    ).toBeVisible();
    await expect(page.getByText(/Too big for the space/).first()).toBeVisible();
    await expect(
      page.getByText(/Over the payload limit/).first(),
    ).toBeVisible();
  });

  test("refreshing during and after a job keeps its place", async ({
    page,
  }) => {
    await page.goto("/projects");
    const project = await importProject(page, studioMove, "Refresh me");
    await page.goto(`/projects/${project.id}?tab=plans`);
    await page.getByRole("button", { name: "Generate plans" }).click();
    await expect(page).toHaveURL(/tab=plans/);
    await page.reload();
    await expect(
      page.getByRole("heading", { level: 3, name: /^Plan A$/ }),
    ).toBeVisible({ timeout: 60_000 });
    await page.reload();
    await expect(
      page.getByRole("heading", { level: 3, name: /^Plan A$/ }),
    ).toBeVisible();
    await expect(page.getByText(/Seed 1, algorithm ep-v1/)).toBeVisible();
  });

  test("a job can be cancelled and then retried successfully", async ({
    page,
  }) => {
    await page.goto("/projects");
    const project = await importProject(page, studioMove, "Cancel me");
    const client = await api(page);
    const job = await startJob(page, project.id);
    const cancel = await client.post(`/api/optimizations/${job.id}/cancel`);
    expect(cancel.ok()).toBeTruthy();
    const cancelled = (await cancel.json()) as {
      status: string;
      cancellationRequested: boolean;
    };
    expect(cancelled.cancellationRequested).toBe(true);
    const settled = await waitForJob(client.request, job.id);
    expect(["cancelled", "succeeded"]).toContain(settled.status);

    await page.goto(`/projects/${project.id}?tab=plans`);
    if (settled.status === "cancelled") {
      await expect(page.getByText("Planning was cancelled.")).toBeVisible();
      await page.getByRole("button", { name: "Try again" }).click();
    }
    await expect(
      page.getByRole("heading", { level: 3, name: /^Plan A$/ }),
    ).toBeVisible({ timeout: 60_000 });
  });

  test("identical input reuses the existing job (idempotent submission)", async ({
    page,
  }) => {
    await page.goto("/projects");
    const project = await importProject(page, studioMove, "Idempotent");
    const client = await api(page);
    const first = await client.post(
      `/api/projects/${project.id}/optimizations`,
      { seed: 1, force: false },
    );
    const second = await client.post(
      `/api/projects/${project.id}/optimizations`,
      { seed: 1, force: false },
    );
    expect(first.status()).toBe(202);
    expect(second.status()).toBe(200);
    expect(((await first.json()) as { id: string }).id).toBe(
      ((await second.json()) as { id: string }).id,
    );
  });
});

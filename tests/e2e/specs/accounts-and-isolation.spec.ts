import { expect, test, type Browser } from "@playwright/test";
import {
  api,
  importProject,
  register,
  startJob,
  studioMove,
  uniqueEmail,
  waitForJob,
} from "./helpers";

async function ownerWithPlan(browser: Browser) {
  const context = await browser.newContext();
  const page = await context.newPage();
  await page.goto("/projects");
  const project = await importProject(page, studioMove, "Owner project");
  const client = await api(page);
  const job = await startJob(page, project.id);
  const finished = await waitForJob(client.request, job.id);
  const planId = finished.candidates[0]!.id;
  const share = (await (
    await client.post(`/api/projects/${project.id}/shares`, {
      expiresInDays: 1,
    })
  ).json()) as { id: string; token: string };
  return { context, page, project, job, planId, share };
}

test.describe("accounts and isolation", () => {
  test("a registered user claims guest projects and sees them in a new browser context", async ({
    page,
    browser,
  }) => {
    await page.goto("/projects");
    const project = await importProject(page, studioMove, "Claim me");
    const email = uniqueEmail("claimer");
    await page.goto("/account");
    await page.getByRole("tab", { name: "Create account" }).click();
    await page.getByRole("textbox", { name: "Email" }).fill(email);
    await page.locator("input[type=password]").fill("correct-horse-battery");
    await page.getByRole("button", { name: "Create account" }).click();
    await expect(
      page.getByRole("heading", {
        level: 2,
        name: "Guest projects on this browser",
      }),
    ).toBeVisible();
    await page.getByRole("button", { name: "Claim guest projects" }).click();
    await expect(
      page.getByText(/Moved 1 project to your account/),
    ).toBeVisible();

    const fresh = await browser.newContext();
    const other = await fresh.newPage();
    await other.goto("/account");
    await other.getByRole("textbox", { name: "Email" }).fill(email);
    await other.locator("input[type=password]").fill("correct-horse-battery");
    await other.getByRole("button", { name: "Sign in" }).click();
    await expect(
      other.getByRole("heading", { level: 2, name: "Signed in" }),
    ).toBeVisible();
    await other.goto("/projects");
    await expect(
      other.getByRole("link", { name: project.name }).first(),
    ).toBeVisible();
    await fresh.close();
  });

  test("two users cannot cross project, plan, job, revision, checklist, export or share endpoints", async ({
    browser,
  }) => {
    const owner = await ownerWithPlan(browser);
    const intruderContext = await browser.newContext();
    const intruderPage = await intruderContext.newPage();
    await intruderPage.goto("/projects");
    await register(intruderPage, uniqueEmail("intruder"));
    const intruder = await api(intruderPage);
    const { project, job, planId, share } = owner;

    const attempts: Array<[string, () => Promise<{ status(): number }>]> = [
      [
        "GET project",
        () => intruder.request.get(`/api/projects/${project.id}`),
      ],
      ["GET plan", () => intruder.request.get(`/api/plans/${planId}`)],
      ["GET job", () => intruder.request.get(`/api/optimizations/${job.id}`)],
      [
        "PUT placements",
        () =>
          intruder.put(`/api/plans/${planId}/placements`, {
            expectedVersion: 1,
            placements: [],
          }),
      ],
      [
        "POST reset",
        () =>
          intruder.post(`/api/plans/${planId}/reset`, { expectedVersion: 1 }),
      ],
      [
        "PUT progress",
        () =>
          intruder.put(`/api/plans/${planId}/progress`, {
            loadedInstanceIds: [],
          }),
      ],
      [
        "GET export",
        () => intruder.request.get(`/api/projects/${project.id}/export`),
      ],
      [
        "GET shares",
        () => intruder.request.get(`/api/projects/${project.id}/shares`),
      ],
      [
        "POST share",
        () =>
          intruder.post(`/api/projects/${project.id}/shares`, {
            expiresInDays: 7,
          }),
      ],
      [
        "DELETE share",
        () => intruder.del(`/api/projects/${project.id}/shares/${share.id}`),
      ],
      [
        "POST optimization",
        () =>
          intruder.post(`/api/projects/${project.id}/optimizations`, {
            seed: 1,
            force: true,
          }),
      ],
      ["DELETE project", () => intruder.del(`/api/projects/${project.id}`)],
    ];
    for (const [name, call] of attempts) {
      const response = await call();
      expect(response.status(), name).toBe(404);
    }

    // The owner is untouched and the public token shows only the selected plan, read-only.
    const stillThere = await owner.context.request.get(
      `/api/projects/${project.id}`,
    );
    expect(stillThere.status()).toBe(200);
    const anonymous = await browser.newContext();
    const shared = await anonymous.request.get(`/api/share/${share.token}`);
    expect(shared.status()).toBe(200);
    const body = (await shared.json()) as {
      plan: { id: string; projectId: unknown; jobId: unknown };
      projectName: string;
    };
    expect(body.plan.id).toBe(planId);
    expect(body.plan.projectId).toBeNull();
    expect(body.plan.jobId).toBeNull();
    const text = await shared.text();
    expect(text).not.toContain(project.id);
    expect(text).not.toContain("@example.com");
    const mutate = await anonymous.request.post(`/api/plans/${planId}/reset`, {
      data: { expectedVersion: 1 },
    });
    expect(mutate.status()).toBe(400); // no antiforgery token
    await anonymous.close();
    await intruderContext.close();
    await owner.context.close();
  });

  test("revoked and expired share links show a generic unavailable state", async ({
    browser,
  }) => {
    const owner = await ownerWithPlan(browser);
    const client = await api(owner.page);
    const viewer = await browser.newContext();
    const viewerPage = await viewer.newPage();
    await viewerPage.goto(`/s/${owner.share.token}`);
    await expect(viewerPage.getByText("Shared read-only plan")).toBeVisible();

    const revoke = await client.del(
      `/api/projects/${owner.project.id}/shares/${owner.share.id}`,
    );
    expect(revoke.status()).toBe(204);
    await viewerPage.goto(`/s/${owner.share.token}`);
    await expect(
      viewerPage.getByRole("heading", {
        level: 1,
        name: "This link is not available",
      }),
    ).toBeVisible();
    await viewerPage.goto(`/s/${"x".repeat(43)}`);
    await expect(
      viewerPage.getByRole("heading", {
        level: 1,
        name: "This link is not available",
      }),
    ).toBeVisible();
    await viewer.close();
    await owner.context.close();
  });
});

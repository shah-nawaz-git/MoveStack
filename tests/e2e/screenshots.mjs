// Captures documentation screenshots from a running stack (default http://localhost:8080).
// Usage: node tests/e2e/screenshots.mjs [baseUrl]
import { chromium } from "@playwright/test";
import { mkdirSync, readFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const baseURL =
  process.argv[2] ?? process.env.E2E_BASE_URL ?? "http://localhost:8080";
const out = resolve(here, "../../docs/screenshots");
mkdirSync(out, { recursive: true });
const studio = JSON.parse(
  readFileSync(resolve(here, "../../examples/studio-move.json"), "utf8"),
);

const browser = await chromium.launch();

async function seed(context) {
  const request = context.request;
  const token = async () =>
    (await (await request.get(`${baseURL}/api/antiforgery/token`)).json())
      .token;
  const headers = async () => ({
    "X-CSRF-TOKEN": await token(),
    "Content-Type": "application/json",
  });
  const mm = (value) => ({ value, unit: "mm" });
  const created = await request.post(`${baseURL}/api/projects`, {
    headers: await headers(),
    data: {
      name: "Studio apartment into a medium van",
      note: null,
      preferredUnits: "metric",
      cargoSpace: {
        name: studio.cargoSpace.name,
        presetId: studio.cargoSpace.presetId ?? null,
        width: mm(studio.cargoSpace.widthMm),
        height: mm(studio.cargoSpace.heightMm),
        depth: mm(studio.cargoSpace.depthMm),
        maxPayload: { value: studio.cargoSpace.maxPayloadG, unit: "g" },
        doorWidth: mm(studio.cargoSpace.doorWidthMm),
        doorHeight: mm(studio.cargoSpace.doorHeightMm),
      },
    },
  });
  const project = await created.json();
  const items = studio.itemTypes.map((item) => ({
    label: item.label,
    color: item.color,
    width: mm(item.widthMm),
    height: mm(item.heightMm),
    depth: mm(item.depthMm),
    weight: { value: item.weightG, unit: "g" },
    quantity: item.quantity,
    mustStayUpright: item.mustStayUpright,
    fragile: item.fragile,
    canHaveItemsOnTop: item.canHaveItemsOnTop,
    maxSupportedLoad: item.maxSupportedLoadG
      ? { value: item.maxSupportedLoadG, unit: "g" }
      : null,
    unloadPriority: item.unloadPriority,
    notes: null,
  }));
  await request.post(`${baseURL}/api/projects/${project.id}/items/bulk`, {
    headers: await headers(),
    data: { expectedVersion: project.version, items },
  });
  const job = await (
    await request.post(`${baseURL}/api/projects/${project.id}/optimizations`, {
      headers: await headers(),
      data: { seed: 1, force: false },
    })
  ).json();
  for (let attempt = 0; attempt < 120; attempt++) {
    const status = (
      await (await request.get(`${baseURL}/api/optimizations/${job.id}`)).json()
    ).status;
    if (status !== "queued" && status !== "running") break;
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
  const share = await (
    await request.post(`${baseURL}/api/projects/${project.id}/shares`, {
      headers: await headers(),
      data: { expiresInDays: 7 },
    })
  ).json();
  return { project, share };
}

async function shot(page, name, options = {}) {
  await page.waitForLoadState("networkidle");
  await page.waitForTimeout(options.settle ?? 600);
  await page.screenshot({
    path: resolve(out, `${name}.png`),
    fullPage: options.fullPage ?? false,
  });
  console.log(`captured ${name}.png`);
}

const desktop = await browser.newContext({
  viewport: { width: 1440, height: 900 },
  deviceScaleFactor: 1,
});
const page = await desktop.newPage();
const { project, share } = await seed(desktop);

await page.goto(`${baseURL}/`);
await page.waitForTimeout(4500); // let the landing animation finish
await shot(page, "landing-1440");
await page.goto(`${baseURL}/start`);
await shot(page, "wizard-space-1440");
await page.goto(`${baseURL}/projects/${project.id}?tab=items`);
await shot(page, "wizard-items-1440", { fullPage: true });
await page.goto(`${baseURL}/projects/${project.id}?tab=plans`);
await page.getByRole("heading", { level: 3, name: /^Plan A$/ }).waitFor();
await shot(page, "plans-1440", { fullPage: true });
await page.goto(`${baseURL}/projects/${project.id}?tab=editor`);
await page.locator("canvas").waitFor();
await page.waitForTimeout(2500);
await page.getByRole("button", { name: "As text" }).click();
await page.locator("#plan-text ol li button").nth(3).click();
await page.getByRole("button", { name: "As text" }).click();
await page.evaluate(() => window.scrollTo(0, 0));
await shot(page, "workspace-editor-1440", { settle: 1500 });
await page.getByRole("button", { name: "Spread out" }).click();
await shot(page, "workspace-exploded-1440", { settle: 1500 });
await page.goto(`${baseURL}/projects/${project.id}?tab=share`);
await shot(page, "share-1440");
await page.goto(`${baseURL}/projects`);
await shot(page, "projects-1440");
await page.goto(`${baseURL}/account`);
await shot(page, "account-1440");
await page.goto(`${baseURL}/projects/${project.id}/print`);
await shot(page, "print-1440", { fullPage: true });

// Light theme + reduced motion
await page.goto(`${baseURL}/settings`);
await page.getByRole("radio", { name: /^Light/ }).click();
await page.getByRole("radio", { name: /^Reduced/ }).click();
await shot(page, "settings-light-1440");
await page.goto(`${baseURL}/projects/${project.id}?tab=editor`);
await page.locator("canvas").waitFor();
await shot(page, "workspace-editor-light-1440", { settle: 2000 });
await page.goto(`${baseURL}/`);
await shot(page, "landing-light-reduced-motion-1440");
await page
  .getByRole("radio", { name: /^Dark/ })
  .click()
  .catch(() => undefined);
await desktop.close();

// Tablet, forced 2D fallback
const tablet = await browser.newContext({
  viewport: { width: 1024, height: 768 },
});
const tabletPage = await tablet.newPage();
await tabletPage.goto(`${baseURL}/s/${share.token}?renderer=2d`);
await shot(tabletPage, "shared-2d-1024", { fullPage: true });
await tablet.close();

const owner2 = await browser.newContext({
  viewport: { width: 1024, height: 768 },
});
const ownerPage = await owner2.newPage();
const seeded2 = await seed(owner2);
await ownerPage.goto(
  `${baseURL}/projects/${seeded2.project.id}?tab=editor&renderer=2d`,
);
await ownerPage.getByTestId("plan-2d").waitFor();
await ownerPage.getByTestId("plan-2d").getByRole("button").nth(2).focus();
await ownerPage.keyboard.press("Enter");
await shot(ownerPage, "workspace-2d-1024", { fullPage: true });
await ownerPage.goto(`${baseURL}/s/${"x".repeat(43)}`);
await shot(ownerPage, "share-expired-1024");
await owner2.close();

// Mobile
const mobile = await browser.newContext({
  viewport: { width: 390, height: 844 },
  isMobile: true,
  hasTouch: true,
  deviceScaleFactor: 2,
});
const mobilePage = await mobile.newPage();
const seeded3 = await seed(mobile);
await mobilePage.goto(`${baseURL}/projects/${seeded3.project.id}/load`);
await mobilePage
  .getByRole("heading", { level: 2, name: /Step 1 of/ })
  .waitFor();
await mobilePage.getByRole("button", { name: "Loaded", exact: true }).click();
await mobilePage.getByRole("button", { name: "Loaded", exact: true }).click();
await shot(mobilePage, "loading-day-390", { fullPage: true });
await mobilePage.goto(`${baseURL}/start`);
await shot(mobilePage, "wizard-space-390", { fullPage: true });
await mobilePage.goto(`${baseURL}/projects/${seeded3.project.id}?tab=plans`);
await mobilePage.getByRole("heading", { level: 3, name: /^Plan A$/ }).waitFor();
await shot(mobilePage, "plans-390", { fullPage: true });
await mobile.close();

await browser.close();

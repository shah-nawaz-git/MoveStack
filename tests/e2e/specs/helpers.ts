import { expect, type APIRequestContext, type Page } from "@playwright/test";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { dirname, resolve } from "node:path";

const here = dirname(fileURLToPath(import.meta.url));
export const studioMove = JSON.parse(
  readFileSync(resolve(here, "../../../examples/studio-move.json"), "utf8"),
) as Record<string, unknown>;
export const impossibleItems = JSON.parse(
  readFileSync(resolve(here, "../../../examples/impossible-item.json"), "utf8"),
) as Record<string, unknown>;

/** Browser-context-bound API client: same cookies as the page, CSRF token fetched on demand. */
export async function api(page: Page) {
  const request = page.context().request;
  const token = async () => {
    const response = await request.get("/api/antiforgery/token");
    expect(response.ok()).toBeTruthy();
    return ((await response.json()) as { token: string }).token;
  };
  const headers = async () => ({
    "X-CSRF-TOKEN": await token(),
    "Content-Type": "application/json",
  });
  return {
    request,
    post: async (path: string, data?: unknown) =>
      request.post(path, { headers: await headers(), data }),
    put: async (path: string, data?: unknown) =>
      request.put(path, { headers: await headers(), data }),
    del: async (path: string) =>
      request.delete(path, { headers: await headers() }),
  };
}

interface ExportLike {
  project: { name: string; note?: string | null; preferredUnits: string };
  cargoSpace: {
    name: string;
    presetId?: string | null;
    widthMm: number;
    heightMm: number;
    depthMm: number;
    maxPayloadG?: number | null;
    doorWidthMm: number;
    doorHeightMm: number;
  };
  itemTypes: Array<
    Record<string, unknown> & {
      widthMm: number;
      heightMm: number;
      depthMm: number;
      weightG: number;
      maxSupportedLoadG?: number | null;
    }
  >;
}

/**
 * Seeds a project the way the UI does (create + bulk items) from one of the example documents.
 * The JSON import endpoint is deliberately rate-limited (5/min), so the suite does not use it here;
 * import/export round-trips are covered by the API integration tests.
 */
export async function importProject(
  page: Page,
  document: unknown,
  name?: string,
) {
  const doc = document as ExportLike;
  const client = await api(page);
  const mm = (value: number) => ({ value, unit: "mm" });
  const created = await client.post("/api/projects", {
    name: name ?? doc.project.name,
    note: doc.project.note ?? null,
    preferredUnits: doc.project.preferredUnits,
    cargoSpace: {
      name: doc.cargoSpace.name,
      presetId: doc.cargoSpace.presetId ?? null,
      width: mm(doc.cargoSpace.widthMm),
      height: mm(doc.cargoSpace.heightMm),
      depth: mm(doc.cargoSpace.depthMm),
      maxPayload: doc.cargoSpace.maxPayloadG
        ? { value: doc.cargoSpace.maxPayloadG, unit: "g" }
        : null,
      doorWidth: mm(doc.cargoSpace.doorWidthMm),
      doorHeight: mm(doc.cargoSpace.doorHeightMm),
    },
  });
  expect(created.status(), await created.text()).toBe(201);
  const project = (await created.json()) as {
    id: string;
    name: string;
    version: number;
  };
  const items = doc.itemTypes.map((item) => ({
    label: item["label"],
    color: item["color"],
    width: mm(item.widthMm),
    height: mm(item.heightMm),
    depth: mm(item.depthMm),
    weight: { value: item.weightG, unit: "g" },
    quantity: item["quantity"],
    mustStayUpright: item["mustStayUpright"],
    fragile: item["fragile"],
    canHaveItemsOnTop: item["canHaveItemsOnTop"],
    maxSupportedLoad: item.maxSupportedLoadG
      ? { value: item.maxSupportedLoadG, unit: "g" }
      : null,
    unloadPriority: item["unloadPriority"],
    notes: item["notes"] ?? null,
  }));
  const bulk = await client.post(`/api/projects/${project.id}/items/bulk`, {
    expectedVersion: project.version,
    items,
  });
  expect(bulk.status(), await bulk.text()).toBe(200);
  return (await bulk.json()) as { id: string; name: string; version: number };
}

export async function startJob(page: Page, projectId: string) {
  const client = await api(page);
  const response = await client.post(
    `/api/projects/${projectId}/optimizations`,
    { seed: 1, force: false },
  );
  expect([200, 202]).toContain(response.status());
  return (await response.json()) as { id: string; status: string };
}

export async function waitForJob(request: APIRequestContext, jobId: string) {
  await expect
    .poll(
      async () =>
        (
          (await (await request.get(`/api/optimizations/${jobId}`)).json()) as {
            status: string;
          }
        ).status,
      { timeout: 60_000, intervals: [250, 500, 1000] },
    )
    .not.toMatch(/queued|running/);
  return (await (await request.get(`/api/optimizations/${jobId}`)).json()) as {
    status: string;
    candidates: {
      id: string;
      placedCount: number;
      unplaced: { reason: string; label: string }[];
    }[];
  };
}

export async function register(
  page: Page,
  email: string,
  password = "correct-horse-battery",
) {
  const client = await api(page);
  const response = await client.post("/api/account/register", {
    email,
    password,
  });
  expect(response.status(), await response.text()).toBe(201);
}

export function uniqueEmail(prefix: string) {
  return `${prefix}-${Date.now()}-${Math.floor(Math.random() * 1e6)}@example.com`;
}

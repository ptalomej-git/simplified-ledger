import { expect, type Page, test } from "@playwright/test";

// The specification's visible labels and roles are used to find everything, as a user would.

const newReference = () => `E2E-${Date.now()}-${Math.floor(Math.random() * 1_000_000)}`;

/** The row that shows a transaction: reference, amount, status and actions together. */
const row = (page: Page, reference: string) =>
  page.getByRole("row").filter({ has: page.getByRole("rowheader", { name: reference, exact: true }) });

const balance = (page: Page, label: string) =>
  page.getByRole("definition").and(page.locator(`dt:text-is("${label}") + dd`));

const cents = (text: string) => Math.round(Number(text.replace(/[€,]/g, "")) * 100);

async function readBalances(page: Page) {
  await expect(balance(page, "Booked balance")).toContainText("€");
  const [booked, reserved, available] = await Promise.all(
    ["Booked balance", "Reserved balance", "Available balance"].map(async (label) =>
      cents(await balance(page, label).innerText()),
    ),
  );
  return { booked, reserved, available };
}

async function create(page: Page, reference: string, amount: string) {
  await page.getByLabel("Reference").fill(reference);
  await page.getByLabel("Amount").fill(amount);
  await page.getByRole("button", { name: "Create suspense" }).click();
}

test.beforeEach(async ({ page }) => {
  await page.goto("/");
});

test("FR-01: shows balances in euros that agree with each other", async ({ page }) => {
  for (const label of ["Booked balance", "Reserved balance", "Available balance"]) {
    await expect(balance(page, label)).toHaveText(/^€[\d,]+\.\d{2}$/);
  }
  const { booked, reserved, available } = await readBalances(page);
  expect(available).toBe(booked - reserved);
});

test("FR-02, FR-03: a created suspense is listed and reserves the money", async ({ page }) => {
  const before = await readBalances(page);
  const reference = newReference();

  await create(page, reference, "1.50");

  await expect(row(page, reference)).toContainText("€1.50");
  await expect(row(page, reference)).toContainText("Suspense");
  await expect(row(page, reference).getByRole("button", { name: "Commit" })).toBeVisible();
  await expect(row(page, reference).getByRole("button", { name: "Unwind" })).toBeVisible();
  expect(await readBalances(page)).toEqual({
    booked: before.booked,
    reserved: before.reserved + 150,
    available: before.available - 150,
  });
});

for (const { action, status, bookedChange } of [
  { action: "Commit", status: "Committed", bookedChange: -200 },
  { action: "Unwind", status: "Unwound", bookedChange: 0 },
]) {
  test(`FR-04, FR-05: ${action} closes a suspense and survives a page refresh`, async ({ page }) => {
    const before = await readBalances(page);
    const expected = {
      booked: before.booked + bookedChange,
      reserved: before.reserved,
      available: before.available + bookedChange,
    };
    const reference = newReference();
    await create(page, reference, "2");

    const heightWithButtons = (await row(page, reference).boundingBox())?.height;

    await row(page, reference).getByRole("button", { name: action }).click();

    await expect(row(page, reference)).toContainText(status);
    await expect(row(page, reference).getByRole("button")).toHaveCount(0);
    expect((await row(page, reference).boundingBox())?.height).toBe(heightWithButtons); // The list must not move.
    await expect.poll(() => readBalances(page)).toEqual(expected);

    await page.reload();
    await expect(row(page, reference)).toContainText(status);
    expect(await readBalances(page)).toEqual(expected);
  });
}

test("FR-05: an amount above the available balance is refused with a reason", async ({ page }) => {
  const before = await readBalances(page);
  const reference = newReference();

  await create(page, reference, "1000000");

  await expect(page.getByRole("alert").filter({ hasText: "exceeds the available balance" })).toBeVisible();
  await expect(row(page, reference)).toHaveCount(0);
  expect(await readBalances(page)).toEqual(before);
});

test("FR-05: an outdated page shows the reason and then the real state", async ({ page, request }) => {
  const reference = newReference();
  await create(page, reference, "1");
  await expect(row(page, reference)).toContainText("Suspense");
  // Somebody else commits it while this page still offers both actions.
  expect((await request.post(`/api/suspenses/${reference}/commit`)).ok()).toBeTruthy();

  await row(page, reference).getByRole("button", { name: "Unwind" }).click();

  await expect(page.getByRole("alert").filter({ hasText: "already committed" })).toBeVisible();
  await expect(row(page, reference)).toContainText("Committed");
});

test("FR-03: the list shows one page at a time", async ({ page, request }) => {
  const oldest = newReference();
  const newest = newReference();
  for (const reference of [oldest, ...Array.from({ length: 19 }, newReference), newest]) {
    expect((await request.post("/api/suspenses", { data: { reference, amountMinor: 1 } })).status()).toBe(201);
  }
  await page.reload();
  await expect(page.getByRole("row")).toHaveCount(21); // The heading and 20 transactions.
  await expect(row(page, newest)).toBeVisible();
  await expect(row(page, oldest)).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Newer" })).toBeDisabled();

  await page.getByRole("button", { name: "Older" }).click();
  await expect(page.getByText("Page 2")).toBeVisible();
  await expect(row(page, oldest)).toBeVisible();
  await expect(row(page, newest)).toHaveCount(0);

  await page.getByRole("button", { name: "Newer" }).click();
  await expect(page.getByText("Page 1")).toBeVisible();
  await expect(row(page, newest)).toBeVisible();
  await expect(row(page, oldest)).toHaveCount(0);
});

test("FR-03: the list can be limited to open suspenses", async ({ page, request }) => {
  const [open, closed] = [newReference(), newReference()];
  await create(page, closed, "1");
  await expect(row(page, closed)).toBeVisible();
  await create(page, open, "1");
  await expect(row(page, open)).toBeVisible();
  expect((await request.post(`/api/suspenses/${closed}/unwind`)).ok()).toBeTruthy();

  await page.getByLabel("Show suspenses only").check();
  await expect(row(page, closed)).toHaveCount(0);
  await expect(row(page, open)).toBeVisible();

  await page.getByLabel("Show suspenses only").uncheck();
  await expect(row(page, closed)).toContainText("Unwound");
});

test("NFR-03: the form does not take a reference or an amount that is too long", async ({ page }) => {
  const reference = page.getByLabel("Reference");
  await reference.fill("R".repeat(64));
  await reference.press("End");
  await reference.press("R");
  await expect(reference).toHaveValue("R".repeat(64));
  await expect(page.getByRole("alert").filter({ hasText: "at most 64 characters" })).toBeVisible();

  const amount = page.getByLabel("Amount");
  await amount.fill("9999999999999.99");
  await amount.fill("99999999999999");
  await expect(amount).toHaveValue("9999999999999.99");
  await expect(page.getByRole("alert").filter({ hasText: "too large" })).toBeVisible();

  await page.getByRole("button", { name: "Create suspense" }).click();
  await expect(page.getByRole("alert").filter({ hasText: "exceeds the available balance" })).toBeVisible();
});

test("FR-03: a long reference does not change the height of its row", async ({ page }) => {
  const short = newReference();
  const long = newReference().padEnd(64, "W");
  await create(page, short, "1");
  await expect(row(page, short)).toBeVisible();
  await create(page, long, "1");
  await expect(row(page, long)).toBeVisible();

  expect((await row(page, long).boundingBox())?.height).toBe((await row(page, short).boundingBox())?.height);
});

test("FR-05: an unreachable server is reported and the page recovers", async ({ page }) => {
  const before = await readBalances(page);
  const reference = newReference();
  await page.route("**/api/**", (route) => route.abort());

  await create(page, reference, "1");

  await expect(page.getByRole("alert").filter({ hasText: "cannot be reached" })).toBeVisible();
  await expect(row(page, reference)).toHaveCount(0);
  await expect(page.getByLabel("Reference")).toHaveValue(reference); // Nothing has to be typed again.

  await page.unroute("**/api/**");
  await page.getByRole("button", { name: "Create suspense" }).click();
  await expect(row(page, reference)).toContainText("Suspense");
  expect(await readBalances(page)).toEqual({ ...before, reserved: before.reserved + 100, available: before.available - 100 });
});

test("FR-05: a creation whose answer was lost can be repeated safely", async ({ page }) => {
  const before = await readBalances(page);
  const reference = newReference();
  // The server records the suspense, but the browser never receives the answer.
  await page.route("**/api/suspenses", async (route) => {
    await route.fetch();
    await route.abort();
  });
  await create(page, reference, "1");
  await expect(page.getByRole("alert").filter({ hasText: "cannot be reached" })).toBeVisible();
  await expect(row(page, reference)).toContainText("Suspense"); // The reloaded list shows the truth.

  await page.unroute("**/api/suspenses");
  await page.getByRole("button", { name: "Create suspense" }).click();

  await expect(page.getByText("Nothing was changed")).toBeVisible();
  expect(await readBalances(page)).toEqual({ ...before, reserved: before.reserved + 100, available: before.available - 100 });
});

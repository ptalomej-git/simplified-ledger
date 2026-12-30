export type Ledger = { bookedMinor: number; reservedMinor: number; availableMinor: number };
export type Status = "Suspense" | "Committed" | "Unwound";
export type Transaction = { reference: string; amountMinor: number; status: Status };

const PAGE_SIZE = 50;

async function send(path: string, init?: RequestInit): Promise<Response> {
  let response: Response;
  try {
    response = await fetch(path, { cache: "no-store", ...init });
  } catch {
    throw new Error("The server cannot be reached. The list below may be out of date.");
  }
  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    throw new Error(problem?.detail ?? "The server could not complete the request. Please try again.");
  }
  return response;
}

export async function getLedger(): Promise<Ledger> {
  return (await send("/api/ledger")).json();
}

/** One page, newest first, starting after the given transaction. */
export async function getTransactions(after?: string, openOnly = false): Promise<{ items: Transaction[]; hasMore: boolean }> {
  const query = new URLSearchParams({ limit: String(PAGE_SIZE) });
  if (after) query.set("after", after);
  if (openOnly) query.set("open", "true");
  const response = await send(`/api/suspenses?${query}`);
  return { items: await response.json(), hasMore: response.headers.has("Link") };
}

export async function createSuspense(reference: string, amountMinor: number) {
  const response = await send("/api/suspenses", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ reference, amountMinor }),
  });
  return { transaction: (await response.json()) as Transaction, isNew: response.status === 201 };
}

export async function closeSuspense(reference: string, action: "commit" | "unwind"): Promise<Transaction> {
  return (await send(`/api/suspenses/${encodeURIComponent(reference)}/${action}`, { method: "POST" })).json();
}

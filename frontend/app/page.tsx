"use client";

import { type FormEvent, useCallback, useEffect, useRef, useState } from "react";
import { closeSuspense, createSuspense, getLedger, getTransactions, type Ledger, type Transaction } from "./api";
import { statusLabels } from "./labels";
import { formatCents, parseEuros } from "./money";

type Message = { kind: "error" | "success"; text: string };

export default function LedgerPage() {
  const [ledger, setLedger] = useState<Ledger | null>(null);
  const [transactions, setTransactions] = useState<Transaction[] | null>(null);
  const [hasMore, setHasMore] = useState(false);
  const [reference, setReference] = useState("");
  const [amount, setAmount] = useState("");
  const [message, setMessage] = useState<Message | null>(null);
  const [busy, setBusy] = useState(false);
  const [loadMoreFailed, setLoadMoreFailed] = useState(false);
  // One request sequence at a time: an older answer can never overwrite a newer one.
  const running = useRef(false);

  const run = useCallback(async (work: () => Promise<void>) => {
    if (running.current) return;
    running.current = true;
    setBusy(true);
    try {
      await work();
    } catch (error) {
      setMessage({ kind: "error", text: (error as Error).message });
    } finally {
      running.current = false;
      setBusy(false);
    }
  }, []);

  const reload = useCallback(async () => {
    const [balances, page] = await Promise.all([getLedger(), getTransactions()]);
    setLedger(balances);
    setTransactions(page.items);
    setHasMore(page.hasMore);
    setLoadMoreFailed(false);
  }, []);

  /** Runs an operation; if it fails, shows the reason next to the actual state of the ledger. */
  const operate = (operation: () => Promise<void>) =>
    run(async () => {
      setMessage(null);
      try {
        await operation();
      } catch (error) {
        setMessage({ kind: "error", text: (error as Error).message });
        await reload().catch(() => undefined);
      }
    });

  const create = (event: FormEvent) => {
    event.preventDefault();
    const cents = parseEuros(amount);
    if (!reference.trim()) {
      setMessage({ kind: "error", text: "Enter a reference." });
      return;
    }
    if (cents === null) {
      setMessage({ kind: "error", text: "Enter a positive amount in euros with at most two decimals, for example 200 or 0.50." });
      return;
    }
    void operate(async () => {
      const { transaction, isNew } = await createSuspense(reference.trim(), cents);
      setMessage({
        kind: "success",
        text: isNew
          ? `${transaction.reference}: ${formatCents(transaction.amountMinor)} reserved.`
          : `${transaction.reference} already exists with this amount. Nothing was changed.`,
      });
      setReference("");
      setAmount("");
      await reload();
    });
  };

  const close = (item: Transaction, action: "commit" | "unwind") =>
    operate(async () => {
      const updated = await closeSuspense(item.reference, action);
      setTransactions((current) => current?.map((t) => (t.reference === updated.reference ? updated : t)) ?? null);
      setMessage({ kind: "success", text: `${updated.reference}: ${statusLabels[updated.status].toLowerCase()}.` });
      setLedger(await getLedger());
    });

  const refresh = useCallback(
    () =>
      run(async () => {
        await reload();
        setMessage(null);
      }),
    [run, reload],
  );

  const last = transactions?.at(-1)?.reference;
  const loadMore = useCallback(
    () =>
      run(async () => {
        setLoadMoreFailed(true); // Cleared below, once the page has arrived.
        const page = await getTransactions(last);
        setTransactions((current) => [...(current ?? []), ...page.items]);
        setHasMore(page.hasMore);
        setLoadMoreFailed(false);
      }),
    [run, last],
  );

  useEffect(() => void refresh(), [refresh]);

  // Loads the next page when the button scrolls into view. After a failed load it waits for a click.
  const moreButton = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    if (!moreButton.current || busy || loadMoreFailed) return;
    const observer = new IntersectionObserver(([entry]) => {
      if (entry.isIntersecting) void loadMore();
    });
    observer.observe(moreButton.current);
    return () => observer.disconnect();
  }, [loadMore, busy, loadMoreFailed, hasMore]);

  const balances = [
    ["Booked balance", ledger?.bookedMinor],
    ["Reserved balance", ledger?.reservedMinor],
    ["Available balance", ledger?.availableMinor],
  ] as const;

  return (
    <main>
      <header>
        <h1>Simplified Ledger</h1>
        <button type="button" className="quiet" onClick={() => void refresh()} disabled={busy}>
          Refresh
        </button>
      </header>

      <dl className="balances">
        {balances.map(([label, cents]) => (
          <div key={label}>
            <dt>{label}</dt>
            <dd>{cents === undefined ? "–" : formatCents(cents)}</dd>
          </div>
        ))}
      </dl>

      <form onSubmit={create} noValidate>
        <div>
          <label htmlFor="reference">Reference</label>
          <input id="reference" value={reference} onChange={(e) => setReference(e.target.value)} autoComplete="off" />
        </div>
        <div>
          <label htmlFor="amount">Amount</label>
          <input
            id="amount"
            value={amount}
            onChange={(e) => setAmount(e.target.value)}
            inputMode="decimal"
            placeholder="0.00 €"
            autoComplete="off"
          />
        </div>
        <button type="submit" disabled={busy}>
          Create suspense
        </button>
      </form>

      <div className="message" aria-live="polite">
        {message && (
          <p className={message.kind} role={message.kind === "error" ? "alert" : "status"}>
            {message.text}
          </p>
        )}
      </div>

      <h2>Transactions</h2>
      {transactions?.length === 0 && <p className="empty">No transactions yet.</p>}
      {transactions !== null && transactions.length > 0 && (
        <table>
          <thead>
            <tr>
              <th scope="col">Reference</th>
              <th scope="col" className="number">
                Amount
              </th>
              <th scope="col">Status</th>
              <th scope="col">Actions</th>
            </tr>
          </thead>
          <tbody>
            {transactions.map((item) => (
              <tr key={item.reference}>
                <th scope="row">{item.reference}</th>
                <td className="number">{formatCents(item.amountMinor)}</td>
                <td>
                  <span className={`status ${item.status.toLowerCase()}`}>{statusLabels[item.status]}</span>
                </td>
                <td className="actions">
                  {item.status === "Suspense" && (
                    <>
                      <button type="button" onClick={() => void close(item, "commit")} disabled={busy}>
                        Commit
                      </button>
                      <button type="button" className="quiet" onClick={() => void close(item, "unwind")} disabled={busy}>
                        Unwind
                      </button>
                    </>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {hasMore && (
        <button ref={moreButton} type="button" className="quiet more" onClick={() => void loadMore()} disabled={busy}>
          Load more
        </button>
      )}
    </main>
  );
}

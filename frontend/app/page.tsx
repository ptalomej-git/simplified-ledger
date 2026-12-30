"use client";

import { type FormEvent, useCallback, useEffect, useRef, useState } from "react";
import { closeSuspense, createSuspense, getLedger, getTransactions, type Ledger, type Transaction } from "./api";
import { statusLabels } from "./labels";
import { fitsAmountField, formatCents, parseEuros } from "./money";

const MAX_REFERENCE_LENGTH = 64;

type Message = { kind: "error" | "success"; text: string };
/** What the list shows. `cursors` has the last transaction of every page before this one, so it is empty on page 1. */
type View = { openOnly: boolean; cursors: string[] };

export default function LedgerPage() {
  const [ledger, setLedger] = useState<Ledger | null>(null);
  const [transactions, setTransactions] = useState<Transaction[] | null>(null);
  const [hasOlder, setHasOlder] = useState(false);
  const [view, setView] = useState<View>({ openOnly: false, cursors: [] });
  // The checkbox reacts at once; if its list cannot be loaded, it goes back to what is on the screen.
  const [wantedFilter, setWantedFilter] = useState<boolean | null>(null);
  const [reference, setReference] = useState("");
  const [amount, setAmount] = useState("");
  const [message, setMessage] = useState<Message | null>(null);
  const [busy, setBusy] = useState(false);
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

  /** Loads the balances and one page. The old page stays until the new one has arrived. */
  const load = useCallback(async (next: View) => {
    const [balances, page] = await Promise.all([getLedger(), getTransactions(next.cursors.at(-1), next.openOnly)]);
    setLedger(balances);
    setTransactions(page.items);
    setHasOlder(page.hasMore);
    setView(next);
  }, []);

  /** Runs an operation; if it fails, shows the reason next to the actual state of the ledger. */
  const operate = (operation: () => Promise<void>) =>
    run(async () => {
      setMessage(null);
      try {
        await operation();
      } catch (error) {
        setMessage({ kind: "error", text: (error as Error).message });
        await load(view).catch(() => undefined);
      }
    });

  // Too long input is refused as a whole. The maxLength attribute would silently cut pasted text into another value.
  const changeReference = (text: string) => {
    if (text.length <= MAX_REFERENCE_LENGTH) setReference(text);
    else setMessage({ kind: "error", text: `A reference has at most ${MAX_REFERENCE_LENGTH} characters.` });
  };

  const changeAmount = (text: string) => {
    if (fitsAmountField(text)) setAmount(text);
    else setMessage({ kind: "error", text: "The amount is too large: at most 9999999999999.99 euros." });
  };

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
      await load({ ...view, cursors: [] }); // The new transaction is at the top of page 1.
    });
  };

  const close = (item: Transaction, action: "commit" | "unwind") =>
    operate(async () => {
      const updated = await closeSuspense(item.reference, action);
      setTransactions((current) => current?.map((t) => (t.reference === updated.reference ? updated : t)) ?? null);
      setMessage({ kind: "success", text: `${updated.reference}: ${statusLabels[updated.status].toLowerCase()}.` });
      setLedger(await getLedger());
    });

  const show = useCallback(
    (next: View) =>
      run(async () => {
        await load(next);
        setMessage(null);
      }),
    [run, load],
  );

  useEffect(() => void show({ openOnly: false, cursors: [] }), [show]);

  const filter = async (openOnly: boolean) => {
    setWantedFilter(openOnly);
    await show({ openOnly, cursors: [] });
    setWantedFilter(null);
  };
  const last = transactions?.at(-1)?.reference;

  const balances = [
    ["Booked balance", ledger?.bookedMinor],
    ["Reserved balance", ledger?.reservedMinor],
    ["Available balance", ledger?.availableMinor],
  ] as const;

  return (
    <main>
      <header>
        <h1>Simplified Ledger</h1>
        <button type="button" className="quiet" onClick={() => void show(view)} disabled={busy}>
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
          <input id="reference" value={reference} onChange={(e) => changeReference(e.target.value)} autoComplete="off" />
        </div>
        <div>
          <label htmlFor="amount">Amount</label>
          <input
            id="amount"
            value={amount}
            onChange={(e) => changeAmount(e.target.value)}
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

      <div className="list-heading">
        <h2>Transactions</h2>
        <nav aria-label="Pages">
          <button
            type="button"
            className="quiet"
            onClick={() => void show({ ...view, cursors: view.cursors.slice(0, -1) })}
            disabled={busy || view.cursors.length === 0}
          >
            ← Newer
          </button>
          <span>Page {view.cursors.length + 1}</span>
          <button
            type="button"
            className="quiet"
            onClick={() => last && void show({ ...view, cursors: [...view.cursors, last] })}
            disabled={busy || !hasOlder}
          >
            Older →
          </button>
        </nav>
        <label>
          <input
            type="checkbox"
            checked={wantedFilter ?? view.openOnly}
            onChange={(e) => void filter(e.target.checked)}
            disabled={busy}
          />
          Show suspenses only
        </label>
      </div>
      {transactions?.length === 0 && (
        <p className="empty">{view.openOnly ? "No suspenses." : "No transactions yet."}</p>
      )}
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
                <th scope="row" title={item.reference}>
                  <span className="reference">{item.reference}</span>
                </th>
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
    </main>
  );
}

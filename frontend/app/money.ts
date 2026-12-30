const euros = new Intl.NumberFormat("en-IE", { style: "currency", currency: "EUR" });

export function formatCents(cents: number): string {
  return euros.format(cents / 100);
}

/**
 * Whether the amount field accepts this text. The limit of 13 digits before the decimals keeps the cents exact in
 * JavaScript (2^53) and is far below the bigint of the database.
 */
export function fitsAmountField(text: string): boolean {
  return text.length <= "9999999999999.99".length && !/\d{14}/.test(text);
}

/**
 * Turns text such as "200", "0.50" or "0,50" into cents without floating-point arithmetic.
 * Returns null for anything else, including "1,000": it could mean one euro or a thousand.
 */
export function parseEuros(text: string): number | null {
  const match = /^(\d{1,13})(?:[.,](\d{1,2}))?$/.exec(text.trim());
  if (!match) return null;
  const cents = Number(match[1] + (match[2] ?? "").padEnd(2, "0"));
  return cents > 0 ? cents : null;
}

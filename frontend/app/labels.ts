import type { Status } from "./api";

/** What the user reads for each status. The API's values are codes; a translation would replace only these texts. */
export const statusLabels: Record<Status, string> = {
  Suspense: "Suspense",
  Committed: "Committed",
  Unwound: "Unwound",
};

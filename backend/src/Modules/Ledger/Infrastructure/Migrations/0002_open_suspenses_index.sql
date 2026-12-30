-- For the list of open suspenses, newest first. It contains only them, so it stays small however long the history grows.
CREATE INDEX ix_suspenses_open ON ledger.suspenses (id) WHERE status = 'Suspense';

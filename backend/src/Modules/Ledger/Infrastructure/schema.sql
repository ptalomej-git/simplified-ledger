-- Runs on every start and never overwrites existing data.
-- The lock keeps two instances from creating the schema at the same time.
SELECT pg_advisory_xact_lock(4242);

-- The module keeps its tables in its own schema; other modules must not use them.
CREATE SCHEMA IF NOT EXISTS ledger;

-- One row that every write updates. The free space is meant for new row versions, so that updates stay HOT.
-- booked and reserved must stay out of indexes for the same reason.
CREATE TABLE IF NOT EXISTS ledger.ledger (
    id       smallint PRIMARY KEY CHECK (id = 1),
    booked   bigint   NOT NULL CHECK (booked >= 0),
    reserved bigint   NOT NULL CHECK (reserved >= 0),
    CHECK (reserved <= booked)
) WITH (fillfactor = 50);

CREATE TABLE IF NOT EXISTS ledger.suspenses (
    id         bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    reference  varchar(64) COLLATE "C" NOT NULL UNIQUE,
    amount     bigint      NOT NULL CHECK (amount > 0),
    status     varchar(16) NOT NULL DEFAULT 'Suspense'
               CHECK (status IN ('Suspense', 'Committed', 'Unwound')),
    created_at timestamptz NOT NULL DEFAULT now(),
    closed_at  timestamptz,
    CHECK ((status = 'Suspense') = (closed_at IS NULL))
);

COMMENT ON COLUMN ledger.ledger.booked IS 'EUR cents';
COMMENT ON COLUMN ledger.ledger.reserved IS 'EUR cents; equals the sum of suspenses in status Suspense';
COMMENT ON COLUMN ledger.suspenses.amount IS 'EUR cents';

INSERT INTO ledger.ledger (id, booked, reserved) VALUES (1, 100000, 0)
ON CONFLICT (id) DO NOTHING;

-- One row that every write updates. The free space is meant for new row versions, so that updates stay HOT.
-- booked and reserved must stay out of indexes for the same reason.
CREATE TABLE ledger.ledger (
    id       smallint NOT NULL,
    booked   bigint   NOT NULL,
    reserved bigint   NOT NULL,
    CONSTRAINT pk_ledger PRIMARY KEY (id),
    CONSTRAINT ck_ledger_single_row CHECK (id = 1),
    CONSTRAINT ck_ledger_booked_not_negative CHECK (booked >= 0),
    CONSTRAINT ck_ledger_reserved_not_negative CHECK (reserved >= 0),
    CONSTRAINT ck_ledger_reserved_within_booked CHECK (reserved <= booked)
) WITH (fillfactor = 50);

-- The primary key and the unique constraint also create the indexes behind the history order and every lookup.
CREATE TABLE ledger.suspenses (
    id         bigint      GENERATED ALWAYS AS IDENTITY (SEQUENCE NAME ledger.sq_suspenses_id),
    reference  varchar(64) COLLATE "C" NOT NULL,
    amount     bigint      NOT NULL,
    status     varchar(16) NOT NULL DEFAULT 'Suspense',
    created_at timestamptz NOT NULL DEFAULT now(),
    closed_at  timestamptz,
    CONSTRAINT pk_suspenses PRIMARY KEY (id),
    CONSTRAINT uq_suspenses_reference UNIQUE (reference),
    CONSTRAINT ck_suspenses_amount_positive CHECK (amount > 0),
    CONSTRAINT ck_suspenses_status CHECK (status IN ('Suspense', 'Committed', 'Unwound')),
    CONSTRAINT ck_suspenses_closed_at CHECK ((status = 'Suspense') = (closed_at IS NULL))
);

COMMENT ON COLUMN ledger.ledger.booked IS 'EUR cents';
COMMENT ON COLUMN ledger.ledger.reserved IS 'EUR cents; equals the sum of suspenses in status Suspense';
COMMENT ON COLUMN ledger.suspenses.amount IS 'EUR cents';

INSERT INTO ledger.ledger (id, booked, reserved) VALUES (1, 100000, 0);

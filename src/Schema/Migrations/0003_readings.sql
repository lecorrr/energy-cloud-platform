create table readings (
    customer_id uuid not null constraint readings_belong_to_a_customer references customers on delete restrict,
    -- The app makes it once per reading, so a request that is sent again is the same reading.
    id uuid not null,
    kwh integer not null constraint readings_fit_on_a_meter check (kwh between 0 and 9999999),
    taken_at timestamptz not null,
    received_at timestamptz not null default now(),
    constraint readings_one_per_id primary key (customer_id, id)
);

create index readings_by_time on readings (customer_id, taken_at desc);

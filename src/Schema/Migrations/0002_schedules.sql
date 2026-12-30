-- Needed for the key of outages, which holds two values that must be equal beside the period that must not overlap.
create extension btree_gist;

-- Every schedule of the grid operator, as it came. None is ever changed: a newer one takes its place.
create table schedules (
    version bigint generated always as identity primary key,
    message_id text not null constraint schedules_one_per_message unique,
    day date not null,
    issued_at timestamptz not null,
    received_at timestamptz not null default now()
);

create table outages (
    version bigint not null constraint outages_belong_to_a_schedule references schedules on delete cascade,
    queue outage_queue not null,
    period tstzrange not null constraint outages_have_a_start_and_an_end
        check (not lower_inf(period) and not upper_inf(period)),
    constraint outages_do_not_overlap primary key (version, queue, period without overlaps)
);

-- The schedule that counts for each day: the one that was issued last, however late an older one arrives.
create view current_schedules as
select distinct on (day) version, day, issued_at
from schedules
order by day, issued_at desc, version desc;

create index schedules_by_day on schedules (day, issued_at desc, version desc);

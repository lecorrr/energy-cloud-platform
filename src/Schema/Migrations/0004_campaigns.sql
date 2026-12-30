-- A campaign tells the phones about one version of a schedule.
create table campaigns (
    version bigint primary key constraint campaigns_announce_a_schedule references schedules on delete cascade,
    queues outage_queue[] not null,
    phones integer not null constraint campaigns_count_phones check (phones >= 0),
    state text not null default 'sending' constraint campaigns_state check (state in ('sending', 'done', 'superseded')),
    -- Everybody up to this phone was told.
    last_phone bigint not null default 0,
    told integer not null default 0 constraint campaigns_count_told check (told >= 0),
    started_at timestamptz not null default now(),
    finished_at timestamptz,
    constraint campaigns_end_when_finished check ((state = 'sending') = (finished_at is null))
);

create index campaigns_to_send on campaigns (version) where state = 'sending';

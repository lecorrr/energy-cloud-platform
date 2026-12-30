-- The outage queue of an address, such as 3.1.
create domain outage_queue as text
    constraint outage_queue_is_one_of_twelve check (value ~ '^[1-6]\.[12]$');

create table customers (
    id uuid primary key,
    queue outage_queue not null,
    -- In kopiykas of hryvnia. Below zero the customer owes us.
    balance_kopiykas bigint not null
);

create table phones (
    -- A campaign goes through the phones in this order and continues here after a crash.
    id bigint generated always as identity primary key,
    customer_id uuid not null constraint phones_belong_to_a_customer references customers on delete cascade,
    -- The address of the app at the push service.
    token text not null constraint phones_one_per_token unique
);

create index phones_by_customer on phones (customer_id);

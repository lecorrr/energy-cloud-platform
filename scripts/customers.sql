-- Invented customers for a cluster that has none. The outside world knows them by their number: see outside/Platform.cs.
insert into customers (id, queue, balance_kopiykas)
select ('00000000-0000-4000-8000-' || lpad(to_hex(n), 12, '0'))::uuid,
       (array['1.1','1.2','2.1','2.2','3.1','3.2','4.1','4.2','5.1','5.2','6.1','6.2'])[1 + n % 12],
       n * 7919 % 200000 - 150000
from generate_series(0, :customers - 1) n
on conflict do nothing;

insert into phones (customer_id, token)
select ('00000000-0000-4000-8000-' || lpad(to_hex(n), 12, '0'))::uuid, 'phone-' || n
from generate_series(0, :customers - 1) n
on conflict do nothing;

analyze customers, phones;

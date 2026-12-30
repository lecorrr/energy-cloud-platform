-- Each service gets what its work needs. The roles are made together with the database, which knows their passwords.
-- The operator does not let anybody in by default, and the name of the database is its business.
do $$
begin
    execute format('grant connect on database %I to api, notifier', current_database());
end
$$;
grant select on customers, schedules, outages, current_schedules, readings to api;
grant insert on schedules, outages, readings to api;

grant select (id, queue) on customers to notifier;
grant select on phones, schedules, outages, current_schedules, campaigns to notifier;
grant insert, update on campaigns to notifier;
-- The push service says when the app is no longer on a phone.
grant delete on phones to notifier;

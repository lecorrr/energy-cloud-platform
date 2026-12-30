using Npgsql;

namespace EnergyCloud.Api.Accounts;

internal sealed record Account(string Queue, long BalanceKopiykas, (int Kwh, DateTimeOffset TakenAt)? LastReading);

internal sealed class AccountStore(NpgsqlDataSource database)
{
    public async Task<Account?> Find(Guid customerId, CancellationToken cancel)
    {
        await using var command = database.CreateCommand(
            """
            select c.queue, c.balance_kopiykas, r.kwh, r.taken_at
            from customers c
            left join lateral (
                select kwh, taken_at from readings where customer_id = c.id order by taken_at desc limit 1
            ) r on true
            where c.id = $1
            """);
        command.Parameters.Add(new() { Value = customerId });
        await using var reader = await command.ExecuteReaderAsync(cancel);
        if (!await reader.ReadAsync(cancel))
        {
            return null;
        }
        return new Account(
            reader.GetString(0),
            reader.GetInt64(1),
            await reader.IsDBNullAsync(2, cancel)
                ? null
                : (reader.GetInt32(2), reader.GetFieldValue<DateTimeOffset>(3)));
    }
}

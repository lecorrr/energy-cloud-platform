using EnergyCloud.Integration.Database;

namespace EnergyCloud.Integration.Api;

public sealed class AccountTests(Postgres server) : ApiTests(server)
{
    [Fact]
    public async Task A_customer_sees_the_balance_and_the_last_reading()
    {
        var customer = await Database.AddCustomer("5.2", balance: -48_215);
        await Database.AddCustomer("1.1", balance: 100);
        await Database.Run(
            """
            insert into readings (customer_id, id, kwh, taken_at) values
                ($1, gen_random_uuid(), 1200, '2026-12-01 10:00+02'), ($1, gen_random_uuid(), 1100, '2026-11-01 10:00+02')
            """, customer);

        var account = await ApiHost.Json(await Api.ClientOf(customer).GetAsync("/v1/account", Cancel));

        Assert.Equal(
            """{"queue":"5.2","balanceKopiykas":-48215,"lastReading":{"kwh":1200,"takenAt":"2026-12-01T10:00:00+02:00"}}""",
            account.GetRawText());
    }

    [Fact]
    public async Task A_customer_without_readings_sees_none()
    {
        var customer = await Database.AddCustomer("5.2");

        var account = await ApiHost.Json(await Api.ClientOf(customer).GetAsync("/v1/account", Cancel));

        Assert.Equal("""{"queue":"5.2","balanceKopiykas":0,"lastReading":null}""", account.GetRawText());
    }
}

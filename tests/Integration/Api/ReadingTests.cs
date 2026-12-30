using System.Net;
using System.Net.Http.Json;
using EnergyCloud.Integration.Database;

namespace EnergyCloud.Integration.Api;

public sealed class ReadingTests(Postgres server) : ApiTests(server)
{
    private static readonly DateTimeOffset _today = DateTimeOffset.UtcNow.AddMinutes(-1);

    [Fact]
    public async Task A_reading_that_is_sent_again_is_the_same_reading()
    {
        var customer = await Database.AddCustomer();
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Created, await Put(customer, id, 1200, _today));
        Assert.Equal(HttpStatusCode.OK, await Put(customer, id, 1200, _today));
        Assert.Equal(1, await Readings(customer));
    }

    [Fact]
    public async Task A_reading_that_is_sent_twenty_times_at_once_is_added_once()
    {
        var customer = await Database.AddCustomer();
        var id = Guid.NewGuid();

        var answers = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Put(customer, id, 1200, _today)));

        Assert.Single(answers, HttpStatusCode.Created);
        Assert.Equal(19, answers.Count(answer => answer == HttpStatusCode.OK));
        Assert.Equal(1, await Readings(customer));
    }

    [Fact]
    public async Task An_id_cannot_be_used_for_other_numbers()
    {
        var customer = await Database.AddCustomer();
        var id = Guid.NewGuid();
        await Put(customer, id, 1200, _today);

        Assert.Equal(HttpStatusCode.Conflict, await Put(customer, id, 1201, _today));
        Assert.Equal(HttpStatusCode.Conflict, await Put(customer, id, 1200, _today.AddSeconds(1)));
        Assert.Equal(1, await Readings(customer));
    }

    [Fact]
    public async Task The_ids_of_one_customer_say_nothing_about_another()
    {
        var (one, other) = (await Database.AddCustomer(), await Database.AddCustomer());
        var id = Guid.NewGuid();
        await Put(one, id, 1200, _today);

        Assert.Equal(HttpStatusCode.Created, await Put(other, id, 80, _today));
        Assert.Equal(1, await Readings(one));
        Assert.Equal(1, await Readings(other));
    }

    [Fact]
    public async Task A_meter_does_not_run_backwards()
    {
        var customer = await Database.AddCustomer();
        await Put(customer, Guid.NewGuid(), 1200, _today.AddDays(-2));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Put(customer, Guid.NewGuid(), 1199, _today));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Put(customer, Guid.NewGuid(), 1201, _today.AddDays(-3)));
        Assert.Equal(HttpStatusCode.Created, await Put(customer, Guid.NewGuid(), 1200, _today));
        Assert.Equal(HttpStatusCode.Created, await Put(customer, Guid.NewGuid(), 1150, _today.AddDays(-3)));
    }

    [Fact]
    public async Task Two_readings_at_once_cannot_make_it_run_backwards()
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var customer = await Database.AddCustomer();

            var answers = await Task.WhenAll(
                Put(customer, Guid.NewGuid(), 1200, _today.AddDays(-1)), Put(customer, Guid.NewGuid(), 1100, _today));

            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], answers.Order());
        }
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(10_000_000, 0)]
    [InlineData(100, 1)]
    [InlineData(100, -61)]
    public async Task What_no_meter_can_show_is_refused(int kwh, int daysFromNow)
    {
        var customer = await Database.AddCustomer();

        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Put(customer, Guid.NewGuid(), kwh, _today.AddDays(daysFromNow)));
        Assert.Equal(0, await Readings(customer));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"kwh": 1200}""")]
    [InlineData("""{"kwh": 12.5, "takenAt": "2026-12-29T10:00:00+02:00"}""")]
    [InlineData("""{"kwh": 1200, "takenAt": "yesterday"}""")]
    public async Task What_is_not_a_reading_is_refused(string text)
    {
        var customer = await Database.AddCustomer();
        using var content = new StringContent(text, null, "application/json");

        var answer = await Api.ClientOf(customer).PutAsync($"/v1/readings/{Guid.NewGuid()}", content, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
    }

    [Fact]
    public async Task A_reading_is_not_confirmed_while_there_is_only_one_copy_of_it()
    {
        var customer = await Database.AddCustomer();
        var id = Guid.NewGuid();
        await Database.WaitForSecondCopy(true);

        // The second time the reading may already be found, but still in one place only.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await Put(customer, id, 1200, _today));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await Put(customer, id, 1200, _today));

        await Database.WaitForSecondCopy(false);
        Assert.Contains(await Put(customer, id, 1200, _today), new[] { HttpStatusCode.OK, HttpStatusCode.Created });
        Assert.Equal(1, await Readings(customer));
    }

    private async Task<HttpStatusCode> Put(Guid customer, Guid id, int kwh, DateTimeOffset takenAt) =>
        (await Api.ClientOf(customer).PutAsJsonAsync($"/v1/readings/{id}", new { kwh, takenAt }, Cancel)).StatusCode;

    private Task<long> Readings(Guid customer) =>
        Database.One<long>("select count(*) from readings where customer_id = $1", customer);
}

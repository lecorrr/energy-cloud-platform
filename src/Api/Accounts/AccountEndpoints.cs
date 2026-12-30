using System.Security.Claims;
using EnergyCloud.Api.Security;
using EnergyCloud.Common;

namespace EnergyCloud.Api.Accounts;

internal static class AccountEndpoints
{
    public static void AddAccounts(this IHostApplicationBuilder builder) => builder.Services.AddSingleton<AccountStore>();

    public static void MapAccounts(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/v1/account", Show).NeedsDatabase();

    private static async Task<IResult> Show(ClaimsPrincipal user, AccountStore store, CancellationToken cancel) =>
        await store.Find(user.CustomerId(), cancel) is { } account
            ? Results.Ok(new
            {
                account.Queue,
                account.BalanceKopiykas,
                LastReading = account.LastReading is { } last ? new { last.Kwh, TakenAt = last.TakenAt.InKyiv() } : null,
            })
            : Results.NotFound();
}

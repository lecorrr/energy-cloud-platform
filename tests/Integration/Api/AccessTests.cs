using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using EnergyCloud.Integration.Database;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace EnergyCloud.Integration.Api;

public sealed class AccessTests(Postgres server) : ApiTests(server)
{
    // Whoever adds a route that needs no token has to add it here too.
    private static readonly string[] _open = ["/health/live", "/health/ready", "/v1/outages/{queue}", "/v1/schedules"];

    [Fact]
    public async Task Every_other_route_needs_a_token()
    {
        var client = Api.CreateClient();
        var closed = Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.Cast<RouteEndpoint>()
            .Where(route => !_open.Contains(route.RoutePattern.RawText))
            .ToList();

        Assert.NotEmpty(closed);
        foreach (var route in closed)
        {
            var method = route.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods.Single();
            var path = route.RoutePattern.RawText!.Replace("{id:guid}", $"{Guid.NewGuid()}", StringComparison.Ordinal);
            using var request = new HttpRequestMessage(new(method), path);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request, Cancel)).StatusCode);
        }
    }

    [Fact]
    public async Task A_route_that_does_not_exist_tells_a_stranger_nothing() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Api.CreateClient().GetAsync("/v1/admin", Cancel)).StatusCode);

    [Fact]
    public async Task A_token_of_the_issuer_is_accepted()
    {
        var customer = await Database.AddCustomer();

        Assert.Equal(HttpStatusCode.OK, await Status(ApiHost.Token(customer)));
    }

    [Fact]
    public async Task Any_other_token_is_not()
    {
        var customer = await Database.AddCustomer();
        using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        Assert.Equal(HttpStatusCode.Unauthorized, await Status(ApiHost.Token(customer, issuer: "https://login.example")));
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(ApiHost.Token(customer, audience: "staff")));
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(ApiHost.Token(customer, validMinutes: -2)));
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(ApiHost.Token(
            customer, key: new(new ECDsaSecurityKey(stranger), SecurityAlgorithms.EcdsaSha256))));
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(Unsigned(ApiHost.Token(customer))));
    }

    [Fact]
    public async Task A_token_without_a_customer_opens_nothing() =>
        Assert.Equal(HttpStatusCode.NotFound, await Status(ApiHost.Token(Guid.NewGuid())));

    private async Task<HttpStatusCode> Status(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/account");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (await Api.CreateClient().SendAsync(request, Cancel)).StatusCode;
    }

    /// <summary>The same claims with "alg": "none", which some libraries used to accept.</summary>
    private static string Unsigned(string token) =>
        $"{Base64UrlEncoder.Encode("""{"alg":"none","typ":"JWT"}""")}.{token.Split('.')[1]}.";
}

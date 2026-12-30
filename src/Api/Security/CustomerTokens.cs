using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using EnergyCloud.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace EnergyCloud.Api.Security;

internal sealed class TokenOptions
{
    public const string Section = "Tokens";

    [Required]
    public string Issuer { get; init; } = "";

    [Required]
    public string Audience { get; init; } = "";

    /// <summary>The issuer's public key for ES256, as PEM.</summary>
    [Required]
    public string PublicKey { get; init; } = "";
}

internal static class CustomerTokens
{
    /// <summary>Every route needs a customer's token, except where the route itself says that it is open.</summary>
    public static void AddCustomerTokens(this IHostApplicationBuilder builder)
    {
        builder.AddCheckedOptions<TokenOptions>(TokenOptions.Section);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        // It comes along and warns that its keys are not stored. Nothing here is signed with them.
        builder.Logging.AddFilter("Microsoft.AspNetCore.DataProtection", LogLevel.Error);
        builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<TokenOptions>>((bearer, tokens) =>
            {
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = tokens.Value.Issuer,
                    ValidAudience = tokens.Value.Audience,
                    ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
                    IssuerSigningKey = ReadKey(tokens.Value.PublicKey),
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });
        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAssertion(context => TryGetCustomer(context.User, out _))
                .Build());
    }

    /// <summary>The customer behind the request. Nothing in the path or the body may say who that is.</summary>
    public static Guid CustomerId(this ClaimsPrincipal user) =>
        TryGetCustomer(user, out var id) ? id : throw new InvalidOperationException("This route is open to anybody.");

    private static bool TryGetCustomer(ClaimsPrincipal user, out Guid id) =>
        Guid.TryParse(user.FindFirstValue("sub"), out id);

    private static ECDsaSecurityKey ReadKey(string pem)
    {
        var key = ECDsa.Create();
        key.ImportFromPem(pem);
        return new ECDsaSecurityKey(key);
    }
}

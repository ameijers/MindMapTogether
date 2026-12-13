using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace MindMapTogether.Api.Tests;

/// <summary>
/// Makes tokens like those of Entra ID, signed with our own key. The API under test trusts that key
/// instead of the keys of Microsoft; all other checks are the real ones.
/// </summary>
internal static class TestTokens
{
    public const string TenantId = "11111111-1111-1111-1111-111111111111";
    public const string OtherTenantId = "22222222-2222-2222-2222-222222222222";
    public const string ClientId = "33333333-3333-3333-3333-333333333333";
    public const string WebClientId = "44444444-4444-4444-4444-444444444444";

    private static readonly RsaSecurityKey TrustedKey = new(RSA.Create(2048)) { KeyId = "trusted" };
    private static readonly RsaSecurityKey UnknownKey = new(RSA.Create(2048)) { KeyId = "trusted" };

    public static string For(
        string userId,
        string tenantId = TenantId,
        string audience = ClientId,
        string? scope = "access_as_user",
        bool isExpired = false,
        bool isForged = false,
        string? omit = null)
    {
        var claims = new Dictionary<string, object>
        {
            ["tid"] = tenantId,
            ["oid"] = userId,
            ["sub"] = $"subject-of-{userId}",
            ["name"] = $"Name of {userId}",
            ["ver"] = "2.0",
        };
        if (scope is not null)
        {
            claims["scp"] = scope;
        }

        if (omit is not null)
        {
            claims.Remove(omit);
        }

        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = IssuerOf(tenantId),
            Audience = audience,
            Claims = claims,
            IssuedAt = now.AddHours(-2),
            NotBefore = now.AddHours(-2),
            Expires = isExpired ? now.AddHours(-1) : now.AddHours(1),
            SigningCredentials = new SigningCredentials(
                isForged ? UnknownKey : TrustedKey, SecurityAlgorithms.RsaSha256),
        });
    }

    public static void TrustTestKey(JwtBearerOptions options)
    {
        var configuration = new OpenIdConnectConfiguration { Issuer = IssuerOf(TenantId) };
        configuration.SigningKeys.Add(TrustedKey);

        // Otherwise the issuers of this tenant are looked up online, where it does not exist.
        options.TokenValidationParameters.ValidIssuer = configuration.Issuer;
        options.Configuration = configuration;
        options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
    }

    private static string IssuerOf(string tenantId) => $"https://login.microsoftonline.com/{tenantId}/v2.0";
}

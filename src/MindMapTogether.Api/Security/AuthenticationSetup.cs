using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Identity.Web;
using MindMapTogether.Application.Security;

namespace MindMapTogether.Api.Security;

internal static class AuthenticationSetup
{
    /// <summary>The permission that our own web app asks for. See docs/setup-entra.md.</summary>
    public const string Scope = "access_as_user";

    public const string Section = "AzureAd";

    /// <summary>Entra ID sign-in. Everything needs a valid token, unless an endpoint says otherwise.</summary>
    public static WebApplicationBuilder AddEntraSignIn(this WebApplicationBuilder builder)
    {
        var tenantId = ReadTenantId(builder.Configuration.GetSection(Section));

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddMicrosoftIdentityWebApi(builder.Configuration, Section);

        builder.Services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            options.MapInboundClaims = false;

            var next = options.Events?.OnMessageReceived;
            options.Events ??= new JwtBearerEvents();
            options.Events.OnMessageReceived = async context =>
            {
                if (next is not null)
                {
                    await next(context);
                }

                // Browsers cannot send headers with a WebSocket, so SignalR puts the token in the
                // query string. Only accepted for hubs: a URL ends up in logs and histories.
                if (string.IsNullOrEmpty(context.Token)
                    && context.HttpContext.Request.Path.StartsWithSegments("/hubs")
                    && context.Request.Query["access_token"] is [{ Length: > 0 } token])
                {
                    context.Token = token;
                }
            };
        });

        var signedIn = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireClaim(ClaimConstants.Tid, tenantId)
            .RequireClaim(ClaimConstants.Oid)
            .RequireScope(Scope)
            .Build();
        builder.Services.AddAuthorizationBuilder()
            .SetDefaultPolicy(signedIn)
            .SetFallbackPolicy(signedIn);

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser>(services => new ClaimsCurrentUser(
            services.GetRequiredService<IHttpContextAccessor>().HttpContext?.User
                ?? throw new InvalidOperationException("There is no request, so no current user.")));
        return builder;
    }

    private static string ReadTenantId(IConfigurationSection section)
    {
        var tenantId = section["TenantId"];
        if (string.IsNullOrWhiteSpace(tenantId)
            || string.IsNullOrWhiteSpace(section["ClientId"])
            || string.IsNullOrWhiteSpace(section["WebClientId"]))
        {
            throw new InvalidOperationException(
                "Sign-in is not configured: AzureAd:TenantId, AzureAd:ClientId and AzureAd:WebClientId are required. "
                + "See docs/setup-entra.md for how to set them.");
        }

        // "common" or "organizations" would let in people from any tenant. That needs a list of
        // allowed tenants first (README section 15).
        return Guid.TryParse(tenantId, out var id)
            ? id.ToString()
            : throw new InvalidOperationException("AzureAd:TenantId must be the id of one tenant (a GUID).");
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Finbuckle.MultiTenant.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Opplat.Api.Store.Auth;
using Opplat.Application.Abstractions.Options;
using Opplat.Domain.Models;

namespace Opplat.UnitTest.Store;

public sealed class ShopAuthTests
{
    private const string Secret = "unit-test-shop-signing-secret-0123456789";

    private static ShopCustomerTokenService TokenService(DateTimeOffset? now = null, TimeSpan? lifetime = null)
    {
        var options = Options.Create(new ShopAuthOptions { SigningSecret = Secret, AccessTokenLifetime = lifetime ?? TimeSpan.FromHours(1) });
        var clock = new Mock<TimeProvider>();
        clock.Setup(c => c.GetUtcNow()).Returns(() => now ?? DateTimeOffset.UtcNow);
        return new ShopCustomerTokenService(options, clock.Object);
    }

    // ---------------------------------------------------------------- storefront tokens

    [Fact]
    public async Task Token_IsOnlyValidWithTheKeyOfItsTenant()
    {
        var token = TokenService().Issue("tenant-a", Guid.NewGuid(), "ana@example.com", "Ana").Token;
        var handler = new JsonWebTokenHandler();

        TokenValidationParameters Parameters(string tenant) => new()
        {
            ValidIssuer = "opplat-storefront",
            ValidAudience = ShopTokenKeys.Audience,
            IssuerSigningKey = ShopTokenKeys.For(Secret, tenant)
        };

        Assert.True((await handler.ValidateTokenAsync(token, Parameters("tenant-a"))).IsValid);
        Assert.False((await handler.ValidateTokenAsync(token, Parameters("tenant-b"))).IsValid);
    }

    [Fact]
    public void SigningKey_RequiresAStrongSecret()
    {
        Assert.Throws<InvalidOperationException>(() => ShopTokenKeys.For("short", "tenant-a"));
        Assert.Throws<InvalidOperationException>(() => ShopTokenKeys.For(string.Empty, "tenant-a"));
    }

    private static async Task<(WebApplication App, Func<string?> Tenant, Action<string?> SetTenant)> CreateAppAsync()
    {
        string? currentTenant = null;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ShopAuth:SigningSecret"] = Secret });
        builder.Services.AddShopCustomerAuthentication(builder.Configuration);

        var accessor = new Mock<IMultiTenantContextAccessor<AppTenantInfo>>();
        accessor.SetupGet(a => a.MultiTenantContext).Returns(() => currentTenant is null
            ? null!
            : new MultiTenantContext<AppTenantInfo>(new AppTenantInfo { Id = currentTenant, Identifier = currentTenant }));
        builder.Services.AddSingleton(accessor.Object);

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/me", (HttpContext http) => Results.Ok(http.User.FindFirstValue("sub"))).RequireAuthorization(ShopTokenKeys.Policy);
        app.MapGet("/open", () => Results.Ok()).AllowAnonymous();
        await app.StartAsync();
        return (app, () => currentTenant, tenant => currentTenant = tenant);
    }

    private static async Task<HttpStatusCode> GetMeAsync(WebApplication app, string token, string? requestTenant, Action<string?> setTenant)
    {
        setTenant(requestTenant);
        var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (await client.GetAsync("/me")).StatusCode;
    }

    [Fact]
    public async Task ShopEndpoints_AcceptATokenOnlyInsideItsOwnTenant()
    {
        var (app, _, setTenant) = await CreateAppAsync();
        await using var _ = app;
        var token = TokenService().Issue("tenant-a", Guid.NewGuid(), "ana@example.com", "Ana").Token;

        Assert.Equal(HttpStatusCode.OK, await GetMeAsync(app, token, "tenant-a", setTenant));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeAsync(app, token, "tenant-b", setTenant));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeAsync(app, token, null, setTenant));
    }

    [Fact]
    public async Task ShopEndpoints_RejectExpiredAndForgedTokens()
    {
        var (app, _, setTenant) = await CreateAppAsync();
        await using var _ = app;
        var expired = TokenService(DateTimeOffset.UtcNow.AddHours(-3), TimeSpan.FromHours(1))
            .Issue("tenant-a", Guid.NewGuid(), "ana@example.com", "Ana").Token;
        var forged = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "opplat-storefront",
            Audience = ShopTokenKeys.Audience,
            Expires = DateTime.UtcNow.AddHours(1),
            Claims = new Dictionary<string, object> { ["sub"] = Guid.NewGuid().ToString(), [ShopTokenKeys.TenantClaim] = "tenant-a" },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)) { KeyId = "tenant-a" }, SecurityAlgorithms.HmacSha256)
        });

        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeAsync(app, expired, "tenant-a", setTenant));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeAsync(app, forged, "tenant-a", setTenant));
    }

    // ---------------------------------------------------------------- social ID tokens

    private sealed class FakeProvider
    {
        public const string ClientId = "client-123";
        public const string Issuer = "https://accounts.example.com";

        private readonly RsaSecurityKey _key = new(RSA.Create(2048)) { KeyId = "k1" };

        public ShopSocialIdentityValidator Validator(string issuerInMetadata = Issuer, string provider = "Google", bool? trustEmail = null)
        {
            var configuration = new OpenIdConnectConfiguration { Issuer = issuerInMetadata };
            configuration.SigningKeys.Add(_key);
            var options = Options.Create(new ShopAuthOptions
            {
                Providers = { [provider] = new ShopSocialProviderOptions { ClientId = ClientId, Authority = Issuer, TrustEmail = trustEmail } }
            });
            return new ShopSocialIdentityValidator(
                options, NullLogger<ShopSocialIdentityValidator>.Instance,
                _ => new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration));
        }

        public string IdToken(
            string issuer = Issuer, string audience = ClientId, DateTime? expires = null, string? nonce = null,
            bool? emailVerified = true, string email = "ana@example.com", SecurityKey? signingKey = null,
            IDictionary<string, object>? extraClaims = null)
        {
            var claims = new Dictionary<string, object> { ["sub"] = "user-1", ["email"] = email, ["name"] = "Ana" };
            if (emailVerified is { } verified)
            {
                claims["email_verified"] = verified;
            }

            if (nonce is not null)
            {
                claims["nonce"] = nonce;
            }

            foreach (var (name, value) in extraClaims ?? new Dictionary<string, object>())
            {
                claims[name] = value;
            }

            var now = DateTime.UtcNow;
            return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = issuer,
                Audience = audience,
                NotBefore = expires is null ? now.AddMinutes(-1) : expires.Value.AddHours(-1),
                Expires = expires ?? now.AddMinutes(10),
                Claims = claims,
                SigningCredentials = new SigningCredentials(signingKey ?? _key, SecurityAlgorithms.RsaSha256)
            });
        }
    }

    [Fact]
    public async Task SocialToken_FromTheProvider_IsAccepted()
    {
        var provider = new FakeProvider();

        var result = await provider.Validator().ValidateAsync("google", provider.IdToken(), null);

        Assert.NotNull(result.Identity);
        Assert.Equal("google", result.Identity.Provider);
        Assert.Equal("user-1", result.Identity.Subject);
        Assert.Equal("ana@example.com", result.Identity.Email);
        Assert.True(result.Identity.EmailVerified);
    }

    [Fact]
    public async Task SocialToken_WithTheWrongAudienceIssuerOrSignature_IsRejected()
    {
        var provider = new FakeProvider();
        var validator = provider.Validator();
        var otherKey = new RsaSecurityKey(RSA.Create(2048)) { KeyId = "k1" };

        Assert.Null((await validator.ValidateAsync("google", provider.IdToken(audience: "someone-else"), null)).Identity);
        Assert.Null((await validator.ValidateAsync("google", provider.IdToken(issuer: "https://evil.example.com"), null)).Identity);
        Assert.Null((await validator.ValidateAsync("google", provider.IdToken(signingKey: otherKey), null)).Identity);
        Assert.Null((await validator.ValidateAsync("google", provider.IdToken(expires: DateTime.UtcNow.AddHours(-2)), null)).Identity);
        Assert.Null((await validator.ValidateAsync("google", "not-a-token", null)).Identity);
    }

    [Fact]
    public async Task SocialToken_RejectsTheTokenSignedWithAnSymmetricKey()
    {
        var provider = new FakeProvider();
        var symmetric = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)) { KeyId = "k1" };
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = FakeProvider.Issuer,
            Audience = FakeProvider.ClientId,
            Expires = DateTime.UtcNow.AddMinutes(5),
            Claims = new Dictionary<string, object> { ["sub"] = "x", ["email"] = "a@b.com" },
            SigningCredentials = new SigningCredentials(symmetric, SecurityAlgorithms.HmacSha256)
        });

        Assert.Null((await provider.Validator().ValidateAsync("google", token, null)).Identity);
    }

    [Fact]
    public async Task SocialToken_NonceMustMatchWhenTheTokenCarriesOne()
    {
        var provider = new FakeProvider();
        var validator = provider.Validator();
        var token = provider.IdToken(nonce: "abc");

        Assert.NotNull((await validator.ValidateAsync("google", token, "abc")).Identity);
        Assert.Null((await validator.ValidateAsync("google", token, "other")).Identity);
        Assert.Null((await validator.ValidateAsync("google", token, null)).Identity);
    }

    [Fact]
    public async Task SocialToken_EmailIsOnlyVerifiedWhenTheProviderIsTrustedAndSaysSo()
    {
        var provider = new FakeProvider();

        var unverified = await provider.Validator().ValidateAsync("google", provider.IdToken(emailVerified: false), null);
        var missing = await provider.Validator().ValidateAsync("google", provider.IdToken(emailVerified: null), null);
        var untrustedProvider = await provider.Validator(provider: "Microsoft", trustEmail: false)
            .ValidateAsync("microsoft", provider.IdToken(emailVerified: true), null);

        Assert.False(unverified.Identity!.EmailVerified);
        Assert.False(missing.Identity!.EmailVerified);
        Assert.False(untrustedProvider.Identity!.EmailVerified);
    }

    [Fact]
    public async Task MultiTenantIssuer_MustEmbedTheDirectoryOfTheToken()
    {
        var provider = new FakeProvider();
        var validator = provider.Validator(issuerInMetadata: "https://login.example.com/{tenantid}/v2.0", provider: "Microsoft", trustEmail: false);
        var directory = Guid.NewGuid().ToString();

        var good = provider.IdToken(
            issuer: $"https://login.example.com/{directory}/v2.0", extraClaims: new Dictionary<string, object> { ["tid"] = directory });
        var mismatch = provider.IdToken(
            issuer: $"https://login.example.com/{Guid.NewGuid()}/v2.0", extraClaims: new Dictionary<string, object> { ["tid"] = directory });

        Assert.NotNull((await validator.ValidateAsync("microsoft", good, null)).Identity);
        Assert.Null((await validator.ValidateAsync("microsoft", mismatch, null)).Identity);
    }

    [Fact]
    public async Task DevSignIn_WorksOnlyInDevelopmentAndWhenEnabled()
    {
        var enabled = Options.Create(new ShopAuthOptions { AllowDevSignIn = true });
        ShopSocialIdentityValidator Validator(IOptions<ShopAuthOptions> options, string environment) => new(
            options, NullLogger<ShopSocialIdentityValidator>.Instance, null, Mock.Of<Microsoft.Extensions.Hosting.IHostEnvironment>(e => e.EnvironmentName == environment));

        var dev = Validator(enabled, "Development");
        var production = Validator(enabled, "Production");
        var disabled = Validator(Options.Create(new ShopAuthOptions()), "Development");

        var result = await dev.ValidateAsync("dev", "Ana@Example.com", null);
        Assert.Equal("ana@example.com", result.Identity!.Email);
        Assert.Contains(dev.GetProviders(), p => p.Name == "dev");
        Assert.Null((await dev.ValidateAsync("dev", "not-an-email", null)).Identity);
        Assert.Null((await production.ValidateAsync("dev", "ana@example.com", null)).Identity);
        Assert.Empty(production.GetProviders());
        Assert.Null((await disabled.ValidateAsync("dev", "ana@example.com", null)).Identity);
    }

    [Fact]
    public async Task UnconfiguredProvider_IsNotAvailable()
    {
        var provider = new FakeProvider();
        var validator = provider.Validator();

        Assert.Null((await validator.ValidateAsync("facebook", provider.IdToken(), null)).Identity);
        Assert.Equal([new Opplat.Application.Abstractions.Services.ShopSocialProvider("Google", FakeProvider.ClientId)], validator.GetProviders());
        Assert.Empty(new ShopSocialIdentityValidator(Options.Create(new ShopAuthOptions()), NullLogger<ShopSocialIdentityValidator>.Instance).GetProviders());
    }
}

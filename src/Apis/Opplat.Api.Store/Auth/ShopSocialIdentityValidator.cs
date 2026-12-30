using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;

namespace Opplat.Api.Store.Auth;

/// <summary>Validates OpenID Connect ID tokens issued by the configured social providers (Google, Microsoft, Apple, ...).</summary>
public sealed class ShopSocialIdentityValidator : IShopSocialIdentityValidator
{
    private sealed record KnownProvider(string Authority, bool TrustEmail);

    private static readonly Dictionary<string, KnownProvider> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["google"] = new("https://accounts.google.com", true),
        // Entra does not verify the email claim, so it can never be used to link to an existing account.
        ["microsoft"] = new("https://login.microsoftonline.com/common/v2.0", false),
        ["apple"] = new("https://appleid.apple.com", true)
    };

    private static readonly string[] AllowedAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.EcdsaSha256];

    private readonly IOptions<ShopAuthOptions> _options;
    private readonly Func<string, IConfigurationManager<OpenIdConnectConfiguration>> _managerFactory;
    private readonly ILogger<ShopSocialIdentityValidator> _logger;
    private readonly Dictionary<string, IConfigurationManager<OpenIdConnectConfiguration>> _managers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();
    private readonly JsonWebTokenHandler _handler = new();

    public ShopSocialIdentityValidator(
        IOptions<ShopAuthOptions> options,
        ILogger<ShopSocialIdentityValidator> logger,
        Func<string, IConfigurationManager<OpenIdConnectConfiguration>>? managerFactory = null,
        IHostEnvironment? environment = null)
    {
        _options = options;
        _logger = logger;
        _managerFactory = managerFactory ?? DefaultManager;
        _devSignIn = environment?.IsDevelopment() == true && options.Value.AllowDevSignIn;
    }

    private readonly bool _devSignIn;
    public const string DevProvider = "dev";

    private sealed record ResolvedProvider(string Name, string ClientId, string Authority, bool TrustEmail);

    public IReadOnlyList<ShopSocialProvider> GetProviders()
    {
        var providers = Resolve().Select(p => new ShopSocialProvider(p.Name, p.ClientId)).ToList();
        if (_devSignIn)
        {
            providers.Add(new ShopSocialProvider(DevProvider, DevProvider));
        }

        return providers;
    }

    public async Task<ShopSocialValidation> ValidateAsync(string provider, string idToken, string? nonce, CancellationToken cancellationToken = default)
    {
        if (_devSignIn && provider.Equals(DevProvider, StringComparison.OrdinalIgnoreCase))
        {
            // Development only: the "token" is simply the email to sign in as.
            var email = idToken.Trim().ToLowerInvariant();
            return email.Contains('@') && email.Length <= 256
                ? ShopSocialValidation.Success(new ShopSocialIdentity(DevProvider, email, email, true, email[..email.IndexOf('@')], null))
                : ShopSocialValidation.Failure("Enter a valid email.");
        }

        var resolved = Resolve().FirstOrDefault(p => p.Name.Equals(provider, StringComparison.OrdinalIgnoreCase));
        if (resolved is null)
        {
            return ShopSocialValidation.Failure("This sign-in provider is not available.");
        }

        if (!_handler.CanReadToken(idToken))
        {
            return ShopSocialValidation.Failure("The ID token is not valid.");
        }

        OpenIdConnectConfiguration configuration;
        try
        {
            configuration = await GetManager(resolved).GetConfigurationAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Could not load the OpenID Connect metadata of {Provider}.", resolved.Name);
            return ShopSocialValidation.Failure("The sign-in provider is temporarily unavailable.");
        }

        var parameters = new TokenValidationParameters
        {
            ValidateAudience = true,
            ValidAudience = resolved.ClientId,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = configuration.SigningKeys,
            ValidAlgorithms = AllowedAlgorithms,
            ClockSkew = TimeSpan.FromMinutes(1),
            ValidateIssuer = true
        };

        var issuer = configuration.Issuer ?? resolved.Authority;
        if (issuer.Contains("{tenantid}", StringComparison.OrdinalIgnoreCase))
        {
            // Multi-tenant Entra: the issuer embeds the directory of the user.
            parameters.IssuerValidator = (tokenIssuer, token, _) =>
            {
                string? tenantId = null;
                (token as JsonWebToken)?.TryGetPayloadValue("tid", out tenantId);
                if (!string.IsNullOrEmpty(tenantId) && tokenIssuer == issuer.Replace("{tenantid}", tenantId, StringComparison.OrdinalIgnoreCase))
                {
                    return tokenIssuer;
                }

                throw new SecurityTokenInvalidIssuerException("The issuer is not valid.") { InvalidIssuer = tokenIssuer };
            };
        }
        else
        {
            parameters.ValidIssuers = [issuer, issuer.Replace("https://", string.Empty, StringComparison.Ordinal)];
        }

        var result = await _handler.ValidateTokenAsync(idToken, parameters);
        if (!result.IsValid || result.SecurityToken is not JsonWebToken jwt)
        {
            _logger.LogInformation(result.Exception, "Rejected an ID token for {Provider}.", resolved.Name);
            return ShopSocialValidation.Failure("The ID token is not valid.");
        }

        var tokenNonce = Claim(jwt, "nonce");
        if (!NonceMatches(tokenNonce, nonce))
        {
            return ShopSocialValidation.Failure("The sign-in nonce does not match.");
        }

        var subject = Claim(jwt, "sub");
        if (string.IsNullOrEmpty(subject) || subject.Length > 256)
        {
            return ShopSocialValidation.Failure("The ID token has no subject.");
        }

        var emailVerified = resolved.TrustEmail && bool.TryParse(Claim(jwt, "email_verified"), out var verified) && verified;
        return ShopSocialValidation.Success(new ShopSocialIdentity(
            resolved.Name.ToLowerInvariant(), subject, Claim(jwt, "email"), emailVerified, Claim(jwt, "name"), Claim(jwt, "picture")));
    }

    private static string? Claim(JsonWebToken token, string type) =>
        token.TryGetClaim(type, out var claim) && !string.IsNullOrWhiteSpace(claim.Value) ? claim.Value : null;

    /// <summary>When the token carries a nonce the caller must prove it started the flow; Apple may send the SHA-256 of the nonce.</summary>
    private static bool NonceMatches(string? tokenNonce, string? expected)
    {
        if (string.IsNullOrEmpty(tokenNonce))
        {
            return string.IsNullOrEmpty(expected);
        }

        if (string.IsNullOrEmpty(expected))
        {
            return false;
        }

        var hashed = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(tokenNonce), Encoding.UTF8.GetBytes(expected))
            || tokenNonce.Equals(hashed, StringComparison.OrdinalIgnoreCase);
    }

    private List<ResolvedProvider> Resolve()
    {
        var result = new List<ResolvedProvider>();
        foreach (var (name, settings) in _options.Value.Providers)
        {
            if (string.IsNullOrWhiteSpace(settings.ClientId))
            {
                continue;
            }

            Known.TryGetValue(name, out var known);
            var authority = settings.Authority ?? known?.Authority;
            if (string.IsNullOrWhiteSpace(authority))
            {
                continue;
            }

            result.Add(new ResolvedProvider(name, settings.ClientId.Trim(), authority.TrimEnd('/'), settings.TrustEmail ?? known?.TrustEmail ?? false));
        }

        return result;
    }

    private IConfigurationManager<OpenIdConnectConfiguration> GetManager(ResolvedProvider provider)
    {
        var address = provider.Authority + "/.well-known/openid-configuration";
        lock (_gate)
        {
            if (!_managers.TryGetValue(address, out var manager))
            {
                manager = _managerFactory(address);
                _managers[address] = manager;
            }

            return manager;
        }
    }

    private static IConfigurationManager<OpenIdConnectConfiguration> DefaultManager(string metadataAddress) =>
        new ConfigurationManager<OpenIdConnectConfiguration>(
            metadataAddress, new OpenIdConnectConfigurationRetriever(), new HttpDocumentRetriever { RequireHttps = true });
}

using System.Net;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;

namespace Opplat.Infrastructure.Services.Store;

/// <summary>Development registrar: no domain is really bought. Replace with an Azure/Cloudflare implementation in production.</summary>
public sealed class MockDomainRegistrarService : IDomainRegistrarService
{
    public Task<DomainAvailability> CheckAvailabilityAsync(string domain, CancellationToken cancellationToken = default)
    {
        var normalized = domain.Trim().ToLowerInvariant();
        var price = normalized switch
        {
            _ when normalized.EndsWith(".shop", StringComparison.Ordinal) => 4m,
            _ when normalized.EndsWith(".es", StringComparison.Ordinal) => 9m,
            _ when normalized.EndsWith(".com", StringComparison.Ordinal) => 12m,
            _ => 15m
        };

        // Names containing "taken" simulate an unavailable domain in tests and demos.
        var available = !normalized.Contains("taken", StringComparison.Ordinal);
        return Task.FromResult(new DomainAvailability(normalized, available, price, "EUR"));
    }

    public Task<DomainRegistrationResult> RegisterAsync(string domain, string registrantEmail, CancellationToken cancellationToken = default) =>
        Task.FromResult(new DomainRegistrationResult(true, $"mock_{Guid.NewGuid():N}", DateTime.UtcNow.AddYears(1)));

    public Task<DomainRegistrationResult> RenewAsync(string domain, string registrarReference, CancellationToken cancellationToken = default) =>
        Task.FromResult(new DomainRegistrationResult(true, registrarReference, DateTime.UtcNow.AddYears(1)));
}

/// <summary>A client domain is verified once it resolves to the same address as the storefront host (CNAME or A record).</summary>
public sealed class DnsDomainOwnershipVerifier(IOptions<OnlineStoreOptions> options) : IDomainOwnershipVerifier
{
    public async Task<DomainVerificationResult> VerifyAsync(string host, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        if (settings.SkipDomainVerification)
        {
            return new DomainVerificationResult(true);
        }

        try
        {
            var target = await Dns.GetHostAddressesAsync(settings.StorefrontTargetHost, cancellationToken);
            var actual = await Dns.GetHostAddressesAsync(host, cancellationToken);
            return actual.Intersect(target).Any()
                ? new DomainVerificationResult(true)
                : new DomainVerificationResult(false, $"{host} does not point to {settings.StorefrontTargetHost} yet.");
        }
        catch (System.Net.Sockets.SocketException)
        {
            return new DomainVerificationResult(false, $"{host} could not be resolved yet; DNS changes can take a while to propagate.");
        }
    }
}

/// <summary>Stores images on local disk. Swap for a blob-storage implementation in production.</summary>
public sealed class LocalStoreImageStorage(IOptions<OnlineStoreOptions> options) : IStoreImageStorage
{
    private static readonly Dictionary<string, string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp"
    };

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    private string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, options.Value.LocalImageRoot));

    public async Task<string> SaveAsync(string tenantIdentifier, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        if (!Extensions.TryGetValue(contentType, out var extension))
        {
            throw new ArgumentException("Only JPEG, PNG and WebP images are supported.", nameof(contentType));
        }

        var tenantFolder = new string(tenantIdentifier.ToLowerInvariant().Where(c => char.IsAsciiLetterOrDigit(c) || c == '-').ToArray());
        if (tenantFolder.Length == 0)
        {
            throw new ArgumentException("Invalid tenant identifier.", nameof(tenantIdentifier));
        }

        var key = $"{tenantFolder}/{Guid.NewGuid():N}{extension}";
        var path = ResolvePath(key) ?? throw new InvalidOperationException("Invalid storage key.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = File.Create(path);
        await content.CopyToAsync(file, cancellationToken);
        return key;
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var path = ResolvePath(storageKey);
        if (path is not null && File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    public string GetPublicUrl(string storageKey) => $"/public/store/images/{storageKey}";

    public Task<(Stream Content, string ContentType)?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var path = ResolvePath(storageKey);
        if (path is null || !File.Exists(path) || !ContentTypes.TryGetValue(Path.GetExtension(path), out var contentType))
        {
            return Task.FromResult<(Stream, string)?>(null);
        }

        return Task.FromResult<(Stream, string)?>((File.OpenRead(path), contentType));
    }

    /// <summary>Resolves a key inside the storage root, or null when it would escape it.</summary>
    private string? ResolvePath(string storageKey)
    {
        var root = Root;
        var path = Path.GetFullPath(Path.Combine(root, storageKey));
        return path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? path : null;
    }
}

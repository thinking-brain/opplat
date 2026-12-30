using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Abstractions.Services;
using Opplat.Domain.Entities.Store;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.Application.Features.Store;

// Shoppers of the online store. Their data lives in the tenant's database, so every handler only ever sees
// the customers of the tenant resolved for the request.

public sealed record ShopSocialProviderDto(string Provider, string ClientId);

public sealed record ShopTaxProfileDto(string LegalName, string TaxId, string CountryCode, bool IsBusiness);

public sealed record ShopAddressDto(
    Guid Id,
    string Kind,
    string? Label,
    string RecipientName,
    string? Company,
    string Line1,
    string? Line2,
    string PostalCode,
    string City,
    string? Region,
    string CountryCode,
    string? Phone,
    bool IsDefault);

public sealed record ShopAddressInput(
    string Kind,
    string? Label,
    string RecipientName,
    string? Company,
    string Line1,
    string? Line2,
    string PostalCode,
    string City,
    string? Region,
    string CountryCode,
    string? Phone,
    bool IsDefault);

/// <summary>Only display data is returned; the gateway token is never sent back to the browser.</summary>
public sealed record ShopPaymentMethodDto(
    Guid Id,
    string Provider,
    string? Brand,
    string Last4,
    int ExpMonth,
    int ExpYear,
    string? HolderName,
    bool IsDefault,
    bool Expired);

public sealed record ShopPaymentMethodInput(
    string Provider,
    string Token,
    string? Brand,
    string Last4,
    int ExpMonth,
    int ExpYear,
    string? HolderName,
    bool IsDefault);

public sealed record ShopProfileInput(string DisplayName, string? Phone);

public sealed record ShopCustomerDto(
    Guid Id,
    string Email,
    string DisplayName,
    string? Phone,
    string? PictureUrl,
    ShopTaxProfileDto? TaxProfile,
    IReadOnlyList<ShopAddressDto> Addresses,
    IReadOnlyList<ShopPaymentMethodDto> PaymentMethods);

public sealed record ShopSessionDto(string AccessToken, DateTime ExpiresAt, ShopCustomerDto Customer);

internal static partial class ShopCustomerRules
{
    public const int MaxAddresses = 20;
    public const int MaxPaymentMethods = 10;

    [GeneratedRegex("^[A-Za-z]{2}$")]
    private static partial Regex CountryRegex();

    [GeneratedRegex("^[a-z0-9_-]{1,32}$")]
    private static partial Regex ProviderRegex();

    [GeneratedRegex("^[0-9]{4}$")]
    private static partial Regex Last4Regex();

    public static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Returns the first problem found, or null when every rule passes.</summary>
    public static string? Validate(params (string Field, string? Value, int Max, bool Required)[] rules)
    {
        foreach (var (field, value, max, required) in rules)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                if (required)
                {
                    return $"{field} is required.";
                }

                continue;
            }

            if (value.Trim().Length > max)
            {
                return $"{field} is too long.";
            }
        }

        return null;
    }

    public static bool IsCountryCode(string? value) => value is not null && CountryRegex().IsMatch(value.Trim());

    public static string NormalizeTaxId(string? value) =>
        new string((value ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    public static bool IsProviderName(string? value) => value is not null && ProviderRegex().IsMatch(value);

    public static bool IsLast4(string? value) => value is not null && Last4Regex().IsMatch(value);

    /// <summary>True for a 13-19 digit number that passes the Luhn check, i.e. something that could be a card number.</summary>
    public static bool LooksLikeCardNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var digits = value.Replace(" ", string.Empty).Replace("-", string.Empty);
        if (digits.Length is < 13 or > 19 || !digits.All(char.IsAsciiDigit))
        {
            return false;
        }

        var sum = 0;
        var alternate = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var digit = digits[i] - '0';
            if (alternate)
            {
                digit *= 2;
                if (digit > 9)
                {
                    digit -= 9;
                }
            }

            sum += digit;
            alternate = !alternate;
        }

        return sum % 10 == 0;
    }

    public static bool IsExpired(int month, int year, DateTime utcNow) =>
        year < utcNow.Year || (year == utcNow.Year && month < utcNow.Month);

    public static string FormatAddress(ShopCustomerAddress a) => string.Join(", ",
        new[] { a.RecipientName, a.Company, a.Line1, a.Line2, $"{a.PostalCode} {a.City}", a.Region, a.CountryCode }
            .Where(part => !string.IsNullOrWhiteSpace(part)));

    public static ShopAddressDto ToDto(ShopCustomerAddress a) => new(
        a.Id, a.Kind.ToString(), a.Label, a.RecipientName, a.Company, a.Line1, a.Line2, a.PostalCode, a.City, a.Region,
        a.CountryCode, a.Phone, a.IsDefault);

    public static ShopPaymentMethodDto ToDto(ShopCustomerPaymentMethod p, DateTime utcNow) => new(
        p.Id, p.Provider, p.Brand, p.Last4, p.ExpMonth, p.ExpYear, p.HolderName, p.IsDefault, IsExpired(p.ExpMonth, p.ExpYear, utcNow));

    public static ShopTaxProfileDto ToDto(ShopCustomerTaxProfile t) => new(t.LegalName, t.TaxId, t.CountryCode, t.IsBusiness);

    public static ShopCustomerDto ToDto(ShopCustomer c, DateTime utcNow) => new(
        c.Id,
        c.Email,
        c.DisplayName,
        c.Phone,
        c.PictureUrl,
        c.TaxProfile is null ? null : ToDto(c.TaxProfile),
        c.Addresses.OrderBy(a => a.Kind).ThenByDescending(a => a.IsDefault).ThenBy(a => a.CreatedAt).Select(ToDto).ToList(),
        c.PaymentMethods.OrderByDescending(p => p.IsDefault).ThenBy(p => p.CreatedAt).Select(p => ToDto(p, utcNow)).ToList());

    /// <summary>Loads the active customer with its saved data; null when it does not exist or was disabled.</summary>
    public static Task<ShopCustomer?> LoadAsync(OpplatDbContext db, Guid customerId, bool track, CancellationToken cancellationToken)
    {
        var query = db.ShopCustomers
            .Include(c => c.Addresses)
            .Include(c => c.PaymentMethods)
            .Include(c => c.TaxProfile)
            .AsQueryable();
        if (!track)
        {
            query = query.AsNoTracking();
        }

        return query.FirstOrDefaultAsync(c => c.Id == customerId && c.IsActive, cancellationToken);
    }
}

// ---------------------------------------------------------------- sign in

public sealed record GetShopSocialProvidersQuery : IRequest<StoreResult<IReadOnlyList<ShopSocialProviderDto>>>;

public sealed record ShopSocialSignInCommand(string Provider, string IdToken, string? Nonce) : IRequest<StoreResult<ShopSessionDto>>;

public sealed class GetShopSocialProvidersQueryHandler(IShopSocialIdentityValidator validator)
    : IRequestHandler<GetShopSocialProvidersQuery, StoreResult<IReadOnlyList<ShopSocialProviderDto>>>
{
    public Task<StoreResult<IReadOnlyList<ShopSocialProviderDto>>> Handle(GetShopSocialProvidersQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(StoreResult<IReadOnlyList<ShopSocialProviderDto>>.Ok(
            validator.GetProviders().Select(p => new ShopSocialProviderDto(p.Name, p.ClientId)).ToList()));
}

public sealed class ShopSocialSignInCommandHandler(
    OpplatDbContext db,
    StoreAccess access,
    IStoreTrafficMeter meter,
    IShopSocialIdentityValidator validator,
    IShopCustomerTokenService tokens)
    : IRequestHandler<ShopSocialSignInCommand, StoreResult<ShopSessionDto>>
{
    private const int MaxIdTokenLength = 8192;

    public async Task<StoreResult<ShopSessionDto>> Handle(ShopSocialSignInCommand command, CancellationToken cancellationToken)
    {
        if (access.TenantIdentifier is not { } tenant)
        {
            return StoreResult<ShopSessionDto>.NotFound("Store not found.");
        }

        if (string.IsNullOrWhiteSpace(command.Provider) || string.IsNullOrWhiteSpace(command.IdToken) || command.IdToken.Length > MaxIdTokenLength)
        {
            return StoreResult<ShopSessionDto>.Invalid("A provider and an ID token are required.");
        }

        var decision = await meter.CheckAccessAsync(tenant, cancellationToken);
        if (!decision.Allowed)
        {
            return PublicStoreGate.Refuse<ShopSessionDto>(decision);
        }

        if (!await db.StoreSettings.AsNoTracking().AnyAsync(cancellationToken))
        {
            return StoreResult<ShopSessionDto>.NotFound("Store not found.");
        }

        var validation = await validator.ValidateAsync(command.Provider.Trim(), command.IdToken, command.Nonce, cancellationToken);
        if (validation.Identity is not { } identity)
        {
            return StoreResult<ShopSessionDto>.Unauthorized(validation.Error ?? "The sign-in could not be verified.");
        }

        var provider = identity.Provider.ToLowerInvariant();
        var now = DateTime.UtcNow;
        var linked = await db.ShopCustomerIdentities
            .Include(i => i.ShopCustomer)
            .FirstOrDefaultAsync(i => i.Provider == provider && i.Subject == identity.Subject, cancellationToken);

        ShopCustomer customer;
        if (linked?.ShopCustomer is { } known)
        {
            customer = known;
        }
        else
        {
            var email = identity.Email?.Trim().ToLowerInvariant();
            if (!StoreMapping.IsValidEmail(email))
            {
                return StoreResult<ShopSessionDto>.Invalid("The provider did not share an email address.");
            }

            var existing = await db.ShopCustomers.FirstOrDefaultAsync(c => c.Email == email, cancellationToken);
            if (existing is not null && !identity.EmailVerified)
            {
                // Linking on an unverified email would let anybody take over the account of that address.
                return StoreResult<ShopSessionDto>.Conflict("An account with this email already exists. Sign in with the provider you used before.");
            }

            customer = existing ?? new ShopCustomer
            {
                Id = Guid.NewGuid(),
                Email = email!,
                DisplayName = DisplayNameFor(identity.Name, email!),
                PictureUrl = Truncate(identity.PictureUrl, 500),
                CreatedAt = now,
                ModifiedAt = now
            };
            if (existing is null)
            {
                db.ShopCustomers.Add(customer);
            }

            db.ShopCustomerIdentities.Add(new ShopCustomerIdentity
            {
                Id = Guid.NewGuid(),
                ShopCustomerId = customer.Id,
                Provider = provider,
                Subject = identity.Subject,
                Email = email,
                CreatedAt = now,
                ModifiedAt = now
            });
        }

        if (!customer.IsActive)
        {
            return StoreResult<ShopSessionDto>.Unauthorized("This account is disabled.");
        }

        customer.LastLoginAt = now;
        customer.ModifiedAt = now;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Two first sign-ins of the same person raced on the unique email / identity index.
            return StoreResult<ShopSessionDto>.Conflict("The sign-in could not be completed. Please try again.");
        }

        var profile = await ShopCustomerRules.LoadAsync(db, customer.Id, track: false, cancellationToken);
        var token = tokens.Issue(tenant, customer.Id, customer.Email, customer.DisplayName);
        return StoreResult<ShopSessionDto>.Ok(new ShopSessionDto(token.Token, token.ExpiresAt, ShopCustomerRules.ToDto(profile!, now)));
    }

    private static string DisplayNameFor(string? name, string email)
    {
        var display = ShopCustomerRules.Trim(name) ?? email[..email.IndexOf('@')];
        return Truncate(display, 200)!;
    }

    private static string? Truncate(string? value, int max)
    {
        var trimmed = ShopCustomerRules.Trim(value);
        return trimmed is not null && trimmed.Length > max ? trimmed[..max] : trimmed;
    }
}

// ---------------------------------------------------------------- profile

public sealed record GetMyShopProfileQuery(Guid CustomerId) : IRequest<StoreResult<ShopCustomerDto>>;

public sealed record UpdateMyShopProfileCommand(Guid CustomerId, ShopProfileInput Input) : IRequest<StoreResult<ShopCustomerDto>>;

public sealed record SaveMyTaxProfileCommand(Guid CustomerId, ShopTaxProfileDto Input) : IRequest<StoreResult<ShopCustomerDto>>;

public sealed record DeleteMyTaxProfileCommand(Guid CustomerId) : IRequest<StoreResult<ShopCustomerDto>>;

public sealed record DeleteMyShopAccountCommand(Guid CustomerId) : IRequest<StoreResult<Empty>>;

public sealed record ListMyShopOrdersQuery(Guid CustomerId) : IRequest<StoreResult<IReadOnlyList<StoreOrderDto>>>;

public sealed class GetMyShopProfileQueryHandler(OpplatDbContext db) : IRequestHandler<GetMyShopProfileQuery, StoreResult<ShopCustomerDto>>
{
    public async Task<StoreResult<ShopCustomerDto>> Handle(GetMyShopProfileQuery request, CancellationToken cancellationToken)
    {
        var customer = await ShopCustomerRules.LoadAsync(db, request.CustomerId, track: false, cancellationToken);
        return customer is null
            ? StoreResult<ShopCustomerDto>.Unauthorized()
            : StoreResult<ShopCustomerDto>.Ok(ShopCustomerRules.ToDto(customer, DateTime.UtcNow));
    }
}

public sealed class UpdateMyShopProfileCommandHandler(OpplatDbContext db) : IRequestHandler<UpdateMyShopProfileCommand, StoreResult<ShopCustomerDto>>
{
    public async Task<StoreResult<ShopCustomerDto>> Handle(UpdateMyShopProfileCommand command, CancellationToken cancellationToken)
    {
        var input = command.Input;
        var problem = ShopCustomerRules.Validate(("Name", input.DisplayName, 200, true), ("Phone", input.Phone, 40, false));
        if (problem is not null)
        {
            return StoreResult<ShopCustomerDto>.Invalid(problem);
        }

        var customer = await ShopCustomerRules.LoadAsync(db, command.CustomerId, track: true, cancellationToken);
        if (customer is null)
        {
            return StoreResult<ShopCustomerDto>.Unauthorized();
        }

        var now = DateTime.UtcNow;
        customer.DisplayName = input.DisplayName.Trim();
        customer.Phone = ShopCustomerRules.Trim(input.Phone);
        customer.ModifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<ShopCustomerDto>.Ok(ShopCustomerRules.ToDto(customer, now));
    }
}

public sealed class SaveMyTaxProfileCommandHandler(OpplatDbContext db) : IRequestHandler<SaveMyTaxProfileCommand, StoreResult<ShopCustomerDto>>
{
    public async Task<StoreResult<ShopCustomerDto>> Handle(SaveMyTaxProfileCommand command, CancellationToken cancellationToken)
    {
        var input = command.Input;
        var problem = ShopCustomerRules.Validate(("Legal name", input.LegalName, 200, true), ("Tax id", input.TaxId, 40, true));
        if (problem is not null)
        {
            return StoreResult<ShopCustomerDto>.Invalid(problem);
        }

        var taxId = ShopCustomerRules.NormalizeTaxId(input.TaxId);
        if (taxId.Length is < 5 or > 20)
        {
            return StoreResult<ShopCustomerDto>.Invalid("The tax id is not valid.");
        }

        if (!ShopCustomerRules.IsCountryCode(input.CountryCode))
        {
            return StoreResult<ShopCustomerDto>.Invalid("The country must be a two-letter ISO code.");
        }

        var customer = await ShopCustomerRules.LoadAsync(db, command.CustomerId, track: true, cancellationToken);
        if (customer is null)
        {
            return StoreResult<ShopCustomerDto>.Unauthorized();
        }

        var now = DateTime.UtcNow;
        var tax = customer.TaxProfile;
        if (tax is null)
        {
            tax = new ShopCustomerTaxProfile { Id = Guid.NewGuid(), ShopCustomerId = customer.Id, CreatedAt = now };
            customer.TaxProfile = tax;
            db.ShopCustomerTaxProfiles.Add(tax);
        }

        tax.LegalName = input.LegalName.Trim();
        tax.TaxId = taxId;
        tax.CountryCode = input.CountryCode.Trim().ToUpperInvariant();
        tax.IsBusiness = input.IsBusiness;
        tax.ModifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<ShopCustomerDto>.Ok(ShopCustomerRules.ToDto(customer, now));
    }
}

public sealed class DeleteMyTaxProfileCommandHandler(OpplatDbContext db) : IRequestHandler<DeleteMyTaxProfileCommand, StoreResult<ShopCustomerDto>>
{
    public async Task<StoreResult<ShopCustomerDto>> Handle(DeleteMyTaxProfileCommand command, CancellationToken cancellationToken)
    {
        var customer = await ShopCustomerRules.LoadAsync(db, command.CustomerId, track: true, cancellationToken);
        if (customer is null)
        {
            return StoreResult<ShopCustomerDto>.Unauthorized();
        }

        if (customer.TaxProfile is { } tax)
        {
            db.ShopCustomerTaxProfiles.Remove(tax);
            customer.TaxProfile = null;
            await db.SaveChangesAsync(cancellationToken);
        }

        return StoreResult<ShopCustomerDto>.Ok(ShopCustomerRules.ToDto(customer, DateTime.UtcNow));
    }
}

/// <summary>Erases the shopper and everything saved for them. Past orders are kept (with their snapshots) but unlinked.</summary>
public sealed class DeleteMyShopAccountCommandHandler(OpplatDbContext db) : IRequestHandler<DeleteMyShopAccountCommand, StoreResult<Empty>>
{
    public async Task<StoreResult<Empty>> Handle(DeleteMyShopAccountCommand command, CancellationToken cancellationToken)
    {
        var customer = await db.ShopCustomers
            .Include(c => c.Identities)
            .Include(c => c.Addresses)
            .Include(c => c.PaymentMethods)
            .Include(c => c.TaxProfile)
            .FirstOrDefaultAsync(c => c.Id == command.CustomerId, cancellationToken);
        if (customer is null)
        {
            return StoreResult<Empty>.Unauthorized();
        }

        var orders = await db.OnlineOrders.Where(o => o.ShopCustomerId == customer.Id).ToListAsync(cancellationToken);
        foreach (var order in orders)
        {
            order.ShopCustomerId = null;
        }

        db.ShopCustomerIdentities.RemoveRange(customer.Identities);
        db.ShopCustomerAddresses.RemoveRange(customer.Addresses);
        db.ShopCustomerPaymentMethods.RemoveRange(customer.PaymentMethods);
        if (customer.TaxProfile is not null)
        {
            db.ShopCustomerTaxProfiles.Remove(customer.TaxProfile);
        }

        db.ShopCustomers.Remove(customer);
        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<Empty>.Ok(Empty.Value);
    }
}

public sealed class ListMyShopOrdersQueryHandler(OpplatDbContext db) : IRequestHandler<ListMyShopOrdersQuery, StoreResult<IReadOnlyList<StoreOrderDto>>>
{
    public async Task<StoreResult<IReadOnlyList<StoreOrderDto>>> Handle(ListMyShopOrdersQuery request, CancellationToken cancellationToken)
    {
        if (!await db.ShopCustomers.AsNoTracking().AnyAsync(c => c.Id == request.CustomerId && c.IsActive, cancellationToken))
        {
            return StoreResult<IReadOnlyList<StoreOrderDto>>.Unauthorized();
        }

        var orders = await db.OnlineOrders.AsNoTracking()
            .Include(o => o.Lines)
            .Where(o => o.ShopCustomerId == request.CustomerId)
            .OrderByDescending(o => o.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);
        return StoreResult<IReadOnlyList<StoreOrderDto>>.Ok(orders.Select(StoreMapping.ToDto).ToList());
    }
}

// ---------------------------------------------------------------- addresses

public sealed record SaveMyAddressCommand(Guid CustomerId, Guid? AddressId, ShopAddressInput Input) : IRequest<StoreResult<ShopAddressDto>>;

public sealed record DeleteMyAddressCommand(Guid CustomerId, Guid AddressId) : IRequest<StoreResult<Empty>>;

public sealed class SaveMyAddressCommandHandler(OpplatDbContext db) : IRequestHandler<SaveMyAddressCommand, StoreResult<ShopAddressDto>>
{
    public async Task<StoreResult<ShopAddressDto>> Handle(SaveMyAddressCommand command, CancellationToken cancellationToken)
    {
        var input = command.Input;
        if (!Enum.TryParse<ShopAddressKind>(input.Kind, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
        {
            return StoreResult<ShopAddressDto>.Invalid("The address kind must be Shipping or Billing.");
        }

        var problem = ShopCustomerRules.Validate(
            ("Label", input.Label, 60, false),
            ("Recipient name", input.RecipientName, 200, true),
            ("Company", input.Company, 200, false),
            ("Address", input.Line1, 200, true),
            ("Address line 2", input.Line2, 200, false),
            ("Postal code", input.PostalCode, 20, true),
            ("City", input.City, 100, true),
            ("Region", input.Region, 100, false),
            ("Phone", input.Phone, 40, false));
        if (problem is not null)
        {
            return StoreResult<ShopAddressDto>.Invalid(problem);
        }

        if (!ShopCustomerRules.IsCountryCode(input.CountryCode))
        {
            return StoreResult<ShopAddressDto>.Invalid("The country must be a two-letter ISO code.");
        }

        var customer = await ShopCustomerRules.LoadAsync(db, command.CustomerId, track: true, cancellationToken);
        if (customer is null)
        {
            return StoreResult<ShopAddressDto>.Unauthorized();
        }

        var now = DateTime.UtcNow;
        ShopCustomerAddress address;
        if (command.AddressId is { } id)
        {
            var found = customer.Addresses.FirstOrDefault(a => a.Id == id);
            if (found is null)
            {
                return StoreResult<ShopAddressDto>.NotFound("Address not found.");
            }

            address = found;
        }
        else
        {
            if (customer.Addresses.Count >= ShopCustomerRules.MaxAddresses)
            {
                return StoreResult<ShopAddressDto>.Conflict($"You can save up to {ShopCustomerRules.MaxAddresses} addresses.");
            }

            address = new ShopCustomerAddress { Id = Guid.NewGuid(), ShopCustomerId = customer.Id, CreatedAt = now };
            customer.Addresses.Add(address);
            db.ShopCustomerAddresses.Add(address);
        }

        address.Kind = kind;
        address.Label = ShopCustomerRules.Trim(input.Label);
        address.RecipientName = input.RecipientName.Trim();
        address.Company = ShopCustomerRules.Trim(input.Company);
        address.Line1 = input.Line1.Trim();
        address.Line2 = ShopCustomerRules.Trim(input.Line2);
        address.PostalCode = input.PostalCode.Trim();
        address.City = input.City.Trim();
        address.Region = ShopCustomerRules.Trim(input.Region);
        address.CountryCode = input.CountryCode.Trim().ToUpperInvariant();
        address.Phone = ShopCustomerRules.Trim(input.Phone);
        address.ModifiedAt = now;

        var siblings = customer.Addresses.Where(a => a.Kind == kind && a.Id != address.Id).ToList();
        address.IsDefault = input.IsDefault || !siblings.Any(a => a.IsDefault);
        if (address.IsDefault)
        {
            foreach (var sibling in siblings.Where(a => a.IsDefault))
            {
                sibling.IsDefault = false;
                sibling.ModifiedAt = now;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<ShopAddressDto>.Ok(ShopCustomerRules.ToDto(address));
    }
}

public sealed class DeleteMyAddressCommandHandler(OpplatDbContext db) : IRequestHandler<DeleteMyAddressCommand, StoreResult<Empty>>
{
    public async Task<StoreResult<Empty>> Handle(DeleteMyAddressCommand command, CancellationToken cancellationToken)
    {
        var customer = await ShopCustomerRules.LoadAsync(db, command.CustomerId, track: true, cancellationToken);
        if (customer is null)
        {
            return StoreResult<Empty>.Unauthorized();
        }

        var address = customer.Addresses.FirstOrDefault(a => a.Id == command.AddressId);
        if (address is null)
        {
            return StoreResult<Empty>.NotFound("Address not found.");
        }

        db.ShopCustomerAddresses.Remove(address);
        customer.Addresses.Remove(address);
        if (address.IsDefault)
        {
            var next = customer.Addresses.Where(a => a.Kind == address.Kind).OrderBy(a => a.CreatedAt).FirstOrDefault();
            if (next is not null)
            {
                next.IsDefault = true;
                next.ModifiedAt = DateTime.UtcNow;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<Empty>.Ok(Empty.Value);
    }
}

// ---------------------------------------------------------------- payment methods

public sealed record AddMyPaymentMethodCommand(Guid CustomerId, ShopPaymentMethodInput Input) : IRequest<StoreResult<ShopPaymentMethodDto>>;

public sealed record SetDefaultMyPaymentMethodCommand(Guid CustomerId, Guid PaymentMethodId) : IRequest<StoreResult<ShopPaymentMethodDto>>;

public sealed record DeleteMyPaymentMethodCommand(Guid CustomerId, Guid PaymentMethodId) : IRequest<StoreResult<Empty>>;

public sealed class AddMyPaymentMethodCommandHandler(OpplatDbContext db) : IRequestHandler<AddMyPaymentMethodCommand, StoreResult<ShopPaymentMethodDto>>
{
    public async Task<StoreResult<ShopPaymentMethodDto>> Handle(AddMyPaymentMethodCommand command, CancellationToken cancellationToken)
    {
        var input = command.Input;
        var provider = input.Provider?.Trim().ToLowerInvariant();
        if (!ShopCustomerRules.IsProviderName(provider))
        {
            return StoreResult<ShopPaymentMethodDto>.Invalid("The payment provider is not valid.");
        }

        var problem = ShopCustomerRules.Validate(("Token", input.Token, 200, true), ("Brand", input.Brand, 32, false), ("Holder name", input.HolderName, 100, false));
        if (problem is not null)
        {
            return StoreResult<ShopPaymentMethodDto>.Invalid(problem);
        }

        // Only gateway tokens may be saved: refuse anything that looks like a raw card number.
        if (ShopCustomerRules.LooksLikeCardNumber(input.Token) || ShopCustomerRules.LooksLikeCardNumber(input.HolderName)
            || ShopCustomerRules.LooksLikeCardNumber(input.Brand))
        {
            return StoreResult<ShopPaymentMethodDto>.Invalid("Card numbers cannot be saved. Send the token issued by the payment gateway.");
        }

        var now = DateTime.UtcNow;
        if (!ShopCustomerRules.IsLast4(input.Last4) || input.ExpMonth is < 1 or > 12 || input.ExpYear < 2000 || input.ExpYear > 2100)
        {
            return StoreResult<ShopPaymentMethodDto>.Invalid("The card display data is not valid.");
        }

        if (ShopCustomerRules.IsExpired(input.ExpMonth, input.ExpYear, now))
        {
            return StoreResult<ShopPaymentMethodDto>.Invalid("The card has expired.");
        }

        var customer = await ShopCustomerRules.LoadAsync(db, command.CustomerId, track: true, cancellationToken);
        if (customer is null)
        {
            return StoreResult<ShopPaymentMethodDto>.Unauthorized();
        }

        var token = input.Token.Trim();
        if (customer.PaymentMethods.Any(p => p.Provider == provider && p.ProviderToken == token))
        {
            return StoreResult<ShopPaymentMethodDto>.Conflict("This payment method is already saved.");
        }

        if (customer.PaymentMethods.Count >= ShopCustomerRules.MaxPaymentMethods)
        {
            return StoreResult<ShopPaymentMethodDto>.Conflict($"You can save up to {ShopCustomerRules.MaxPaymentMethods} payment methods.");
        }

        var method = new ShopCustomerPaymentMethod
        {
            Id = Guid.NewGuid(),
            ShopCustomerId = customer.Id,
            Provider = provider!,
            ProviderToken = token,
            Brand = ShopCustomerRules.Trim(input.Brand),
            Last4 = input.Last4,
            ExpMonth = input.ExpMonth,
            ExpYear = input.ExpYear,
            HolderName = ShopCustomerRules.Trim(input.HolderName),
            IsDefault = input.IsDefault || customer.PaymentMethods.Count == 0,
            CreatedAt = now,
            ModifiedAt = now
        };
        if (method.IsDefault)
        {
            foreach (var other in customer.PaymentMethods.Where(p => p.IsDefault))
            {
                other.IsDefault = false;
                other.ModifiedAt = now;
            }
        }

        customer.PaymentMethods.Add(method);
        db.ShopCustomerPaymentMethods.Add(method);
        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<ShopPaymentMethodDto>.Ok(ShopCustomerRules.ToDto(method, now));
    }
}

public sealed class SetDefaultMyPaymentMethodCommandHandler(OpplatDbContext db)
    : IRequestHandler<SetDefaultMyPaymentMethodCommand, StoreResult<ShopPaymentMethodDto>>
{
    public async Task<StoreResult<ShopPaymentMethodDto>> Handle(SetDefaultMyPaymentMethodCommand command, CancellationToken cancellationToken)
    {
        var customer = await ShopCustomerRules.LoadAsync(db, command.CustomerId, track: true, cancellationToken);
        if (customer is null)
        {
            return StoreResult<ShopPaymentMethodDto>.Unauthorized();
        }

        var method = customer.PaymentMethods.FirstOrDefault(p => p.Id == command.PaymentMethodId);
        if (method is null)
        {
            return StoreResult<ShopPaymentMethodDto>.NotFound("Payment method not found.");
        }

        var now = DateTime.UtcNow;
        foreach (var other in customer.PaymentMethods.Where(p => p.IsDefault && p.Id != method.Id))
        {
            other.IsDefault = false;
            other.ModifiedAt = now;
        }

        method.IsDefault = true;
        method.ModifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<ShopPaymentMethodDto>.Ok(ShopCustomerRules.ToDto(method, now));
    }
}

public sealed class DeleteMyPaymentMethodCommandHandler(OpplatDbContext db) : IRequestHandler<DeleteMyPaymentMethodCommand, StoreResult<Empty>>
{
    public async Task<StoreResult<Empty>> Handle(DeleteMyPaymentMethodCommand command, CancellationToken cancellationToken)
    {
        var customer = await ShopCustomerRules.LoadAsync(db, command.CustomerId, track: true, cancellationToken);
        if (customer is null)
        {
            return StoreResult<Empty>.Unauthorized();
        }

        var method = customer.PaymentMethods.FirstOrDefault(p => p.Id == command.PaymentMethodId);
        if (method is null)
        {
            return StoreResult<Empty>.NotFound("Payment method not found.");
        }

        db.ShopCustomerPaymentMethods.Remove(method);
        customer.PaymentMethods.Remove(method);
        if (method.IsDefault)
        {
            var next = customer.PaymentMethods.OrderBy(p => p.CreatedAt).FirstOrDefault();
            if (next is not null)
            {
                next.IsDefault = true;
                next.ModifiedAt = DateTime.UtcNow;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<Empty>.Ok(Empty.Value);
    }
}

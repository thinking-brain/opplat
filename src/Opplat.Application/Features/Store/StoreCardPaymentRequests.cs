using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Domain.Entities.Store;
using Opplat.Infrastructure.Persistance.Data;
using Opplat.Infrastructure.Services.Billing.Redsys;

namespace Opplat.Application.Features.Store;

/// <summary>What the storefront must do to take the shopper to the card payment page.</summary>
/// <param name="Kind"><c>redirect</c>: POST <paramref name="Fields"/> as a form to <paramref name="ActionUrl"/>; <c>test</c>: navigate to it.</param>
public sealed record CardPaymentStartDto(string Kind, string ActionUrl, IReadOnlyDictionary<string, string> Fields);

public sealed record PayOrderRequest(string ReturnBaseUrl, Guid? SavedPaymentMethodId = null, bool SaveCard = false);

public sealed record PayOnlineOrderCommand(string Token, PayOrderRequest Request, Guid? ShopCustomerId)
    : IRequest<StoreResult<CardPaymentStartDto>>;

/// <summary>Result notification posted by Redsys to the server (not by the shopper's browser).</summary>
public sealed record RedsysNotificationCommand(IReadOnlyDictionary<string, string> Fields) : IRequest<StoreResult<Empty>>;

/// <summary>Completes a payment of the simulated provider (development and demos).</summary>
public sealed record SimulateCardPaymentCommand(string Token, bool Approve) : IRequest<StoreResult<OrderConfirmationDto>>;

internal static class StoreCardPayments
{
    public const string RedsysProvider = "redsys";
    public const string TestProvider = "test";
    public const int PaymentWindowMinutes = 30;
    private const int MaxAttempts = 99;

    private static readonly RedsysMerchantParametersBuilder Parameters = new();
    private static readonly RedsysSignatureService Signatures = new();

    public static bool IsEnabled(StoreSettings settings, StorePaymentOptions options) => settings.CardProvider switch
    {
        StoreCardProvider.Redsys => !string.IsNullOrWhiteSpace(settings.RedsysMerchantCode)
            && !string.IsNullOrWhiteSpace(settings.RedsysTerminal)
            && !string.IsNullOrEmpty(settings.RedsysSecretProtected)
            && !string.IsNullOrWhiteSpace(options.NotificationBaseUrl),
        StoreCardProvider.Test => options.AllowTestProvider,
        _ => false
    };

    /// <summary>Redsys Ds_Order: 4-12 characters, the first four numeric. Order number plus attempt keeps it unique per merchant.</summary>
    public static string Reference(OnlineOrder order) =>
        $"{order.Number % 100_000_000:D8}{order.PaymentAttempts % 100:D2}";

    public static bool IsAuthorized(string? responseCode) =>
        int.TryParse(responseCode, NumberStyles.None, CultureInfo.InvariantCulture, out var code) && code is >= 0 and <= 99;

    public static Uri? ParseReturnBase(string? value) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https"
            && string.IsNullOrEmpty(uri.UserInfo)
            && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment)
            ? uri
            : null;

    public static string OrderUrl(Uri returnBase, string token, string? query = null) =>
        $"{returnBase.GetLeftPart(UriPartial.Path).TrimEnd('/')}/order/{Uri.EscapeDataString(token)}{query}";

    /// <summary>Builds the Redsys hosted-page form (signed with the merchant's own key) or the simulated-payment target.</summary>
    public static CardPaymentStartDto BuildStart(
        OnlineOrder order,
        StoreSettings settings,
        string tenant,
        Uri returnBase,
        string? savedToken,
        bool saveCard,
        IStoreSecretProtector protector,
        StorePaymentOptions options)
    {
        if (settings.CardProvider == StoreCardProvider.Test)
        {
            return new CardPaymentStartDto(
                "test", $"{returnBase.GetLeftPart(UriPartial.Path).TrimEnd('/')}/pay/test/{Uri.EscapeDataString(order.PublicToken)}", new Dictionary<string, string>());
        }

        var secret = protector.Unprotect(settings.RedsysSecretProtected!)
            ?? throw new InvalidOperationException("The Redsys secret key of the store cannot be decrypted. Enter it again in the store settings.");
        var reference = order.PaymentReference!;
        var description = $"{settings.StoreName} #{order.Number}";
        var fields = new Dictionary<string, string>
        {
            ["Ds_Merchant_MerchantCode"] = settings.RedsysMerchantCode!,
            ["Ds_Merchant_Terminal"] = settings.RedsysTerminal!,
            ["Ds_Merchant_Order"] = reference,
            ["Ds_Merchant_Amount"] = RedsysMerchantParametersBuilder.FormatAmountMinorUnits(order.TotalAmount),
            ["Ds_Merchant_Currency"] = RedsysMerchantParametersBuilder.CurrencyNumericCode(order.Currency),
            ["Ds_Merchant_TransactionType"] = "0",
            ["Ds_Merchant_MerchantURL"] = $"{options.NotificationBaseUrl.TrimEnd('/')}/public/store/webhooks/redsys/{Uri.EscapeDataString(tenant)}",
            ["Ds_Merchant_UrlOK"] = OrderUrl(returnBase, order.PublicToken),
            ["Ds_Merchant_UrlKO"] = OrderUrl(returnBase, order.PublicToken, "?payment=cancelled"),
            ["Ds_Merchant_ProductDescription"] = description[..Math.Min(125, description.Length)],
            ["Ds_Merchant_MerchantName"] = settings.StoreName[..Math.Min(25, settings.StoreName.Length)]
        };

        if (savedToken is not null)
        {
            fields["Ds_Merchant_Identifier"] = savedToken;
            fields["Ds_Merchant_Cof_Ini"] = "N";
            fields["Ds_Merchant_Cof_Type"] = "C";
        }
        else if (saveCard)
        {
            fields["Ds_Merchant_Identifier"] = "REQUIRED";
            fields["Ds_Merchant_Cof_Ini"] = "S";
            fields["Ds_Merchant_Cof_Type"] = "C";
        }

        var merchantParameters = Parameters.Build(fields);
        return new CardPaymentStartDto(
            "redirect",
            settings.RedsysProduction ? "https://sis.redsys.es/sis/realizarPago" : "https://sis-t.redsys.es:25443/sis/realizarPago",
            new Dictionary<string, string>
            {
                ["Ds_SignatureVersion"] = "HMAC_SHA256_V1",
                ["Ds_MerchantParameters"] = merchantParameters,
                ["Ds_Signature"] = Signatures.ComputeSignature(secret, reference, merchantParameters)
            });
    }

    public static IReadOnlyDictionary<string, string>? Decode(string merchantParameters)
    {
        try
        {
            return Parameters.Decode(merchantParameters);
        }
        catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public static bool VerifySignature(string secret, string reference, string merchantParameters, string signature)
    {
        try
        {
            return Signatures.VerifySignature(secret, reference, merchantParameters, signature);
        }
        catch (Exception ex) when (ex is FormatException or System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }

    public static string AmountOf(OnlineOrder order) => RedsysMerchantParametersBuilder.FormatAmountMinorUnits(order.TotalAmount);

    /// <summary>Keeps the card the shopper chose to save, using only what the gateway returned (token, brand, last four, expiry).</summary>
    public static void SaveCard(
        OpplatDbContext db,
        OnlineOrder order,
        string provider,
        string? token,
        string? brand,
        string? maskedNumber,
        string? expiryYyMm,
        int existingCount)
    {
        if (!order.SaveCardOnPayment || order.ShopCustomerId is not { } customerId || string.IsNullOrWhiteSpace(token)
            || existingCount >= ShopCustomerRules.MaxPaymentMethods)
        {
            return;
        }

        var last4 = maskedNumber is { Length: >= 4 } ? maskedNumber[^4..] : null;
        if (!ShopCustomerRules.IsLast4(last4) || expiryYyMm is not { Length: 4 }
            || !int.TryParse(expiryYyMm[..2], out var year) || !int.TryParse(expiryYyMm[2..], out var month) || month is < 1 or > 12)
        {
            return;
        }

        var now = DateTime.UtcNow;
        db.ShopCustomerPaymentMethods.Add(new ShopCustomerPaymentMethod
        {
            Id = Guid.NewGuid(),
            ShopCustomerId = customerId,
            Provider = provider,
            ProviderToken = token.Trim(),
            Brand = brand,
            Last4 = last4!,
            ExpMonth = month,
            ExpYear = 2000 + year,
            IsDefault = existingCount == 0,
            CreatedAt = now,
            ModifiedAt = now
        });
    }

    public static string? BrandName(string? code) => code switch
    {
        "1" => "visa",
        "2" => "mastercard",
        null or "" => null,
        _ => code.ToLowerInvariant()
    };
}

public sealed class PayOnlineOrderCommandHandler(
    OpplatDbContext db,
    StoreAccess access,
    IStoreTrafficMeter meter,
    IStoreSecretProtector protector,
    IStoreReturnUrlValidator returnUrls,
    IOptions<StorePaymentOptions> options)
    : IRequestHandler<PayOnlineOrderCommand, StoreResult<CardPaymentStartDto>>
{
    public async Task<StoreResult<CardPaymentStartDto>> Handle(PayOnlineOrderCommand command, CancellationToken cancellationToken)
    {
        if (access.TenantIdentifier is not { } tenant)
        {
            return StoreResult<CardPaymentStartDto>.NotFound("Store not found.");
        }

        if (StoreCardPayments.ParseReturnBase(command.Request.ReturnBaseUrl) is not { } returnBase
            || !await returnUrls.IsAllowedAsync(returnBase, tenant, cancellationToken))
        {
            return StoreResult<CardPaymentStartDto>.Invalid("The return address is not valid for this store.");
        }

        var decision = await meter.CheckAccessAsync(tenant, cancellationToken);
        if (!decision.Allowed)
        {
            return PublicStoreGate.Refuse<CardPaymentStartDto>(decision);
        }

        var order = await db.OnlineOrders.Include(o => o.Reservations)
            .FirstOrDefaultAsync(o => o.PublicToken == command.Token, cancellationToken);
        if (order is null)
        {
            return StoreResult<CardPaymentStartDto>.NotFound("Order not found.");
        }

        var now = DateTime.UtcNow;
        if (order.PaymentMethod != OnlinePaymentMethod.Card)
        {
            return StoreResult<CardPaymentStartDto>.Invalid("This order is not paid by card.");
        }

        if (order.Status != OnlineOrderStatus.PendingPayment || order.ReservedUntil <= now)
        {
            return StoreResult<CardPaymentStartDto>.Conflict("This order can no longer be paid. Place it again.");
        }

        var settings = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (settings is null || !StoreCardPayments.IsEnabled(settings, options.Value))
        {
            return StoreResult<CardPaymentStartDto>.Conflict("Card payments are not available in this store.");
        }

        if (order.PaymentAttempts >= 99)
        {
            return StoreResult<CardPaymentStartDto>.Conflict("Too many payment attempts for this order.");
        }

        var request = command.Request;
        string? savedToken = null;
        if (request.SavedPaymentMethodId is { } savedId)
        {
            if (order.ShopCustomerId is null || order.ShopCustomerId != command.ShopCustomerId)
            {
                return StoreResult<CardPaymentStartDto>.Unauthorized("Sign in to pay with a saved card.");
            }

            var saved = await db.ShopCustomerPaymentMethods.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == savedId && p.ShopCustomerId == order.ShopCustomerId, cancellationToken);
            if (saved is null || saved.Provider != StoreCardPayments.RedsysProvider || settings.CardProvider != StoreCardProvider.Redsys)
            {
                return StoreResult<CardPaymentStartDto>.NotFound("Saved card not found.");
            }

            if (ShopCustomerRules.IsExpired(saved.ExpMonth, saved.ExpYear, now))
            {
                return StoreResult<CardPaymentStartDto>.Invalid("The saved card has expired.");
            }

            savedToken = saved.ProviderToken;
        }

        var saveCard = request.SaveCard && savedToken is null && order.ShopCustomerId is not null
            && settings.CardProvider is StoreCardProvider.Redsys or StoreCardProvider.Test;

        order.PaymentAttempts++;
        order.PaymentReference = StoreCardPayments.Reference(order);
        order.PaymentResponseCode = null;
        order.SaveCardOnPayment = saveCard;
        order.ReservedUntil = now.AddMinutes(StoreCardPayments.PaymentWindowMinutes);
        order.ModifiedAt = now;
        foreach (var reservation in order.Reservations.Where(r => r.Status == StockReservationStatus.Active))
        {
            reservation.ExpiresAt = order.ReservedUntil.Value;
        }

        CardPaymentStartDto start;
        try
        {
            start = StoreCardPayments.BuildStart(order, settings, tenant, returnBase, savedToken, saveCard, protector, options.Value);
        }
        catch (InvalidOperationException ex)
        {
            return StoreResult<CardPaymentStartDto>.Conflict(ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<CardPaymentStartDto>.Ok(start);
    }
}

public sealed class RedsysNotificationCommandHandler(OpplatDbContext db, StoreAccess access, IStoreSecretProtector protector)
    : IRequestHandler<RedsysNotificationCommand, StoreResult<Empty>>
{
    public async Task<StoreResult<Empty>> Handle(RedsysNotificationCommand command, CancellationToken cancellationToken)
    {
        if (access.TenantIdentifier is not { } tenant)
        {
            return StoreResult<Empty>.NotFound("Store not found.");
        }

        if (!command.Fields.TryGetValue("Ds_MerchantParameters", out var merchantParameters)
            || !command.Fields.TryGetValue("Ds_Signature", out var signature)
            || StoreCardPayments.Decode(merchantParameters) is not { } parameters
            || !parameters.TryGetValue("Ds_Order", out var reference))
        {
            return StoreResult<Empty>.Invalid("The notification is incomplete.");
        }

        var settings = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var secret = settings is { CardProvider: StoreCardProvider.Redsys, RedsysSecretProtected: { Length: > 0 } protectedSecret }
            ? protector.Unprotect(protectedSecret)
            : null;
        if (secret is null || !StoreCardPayments.VerifySignature(secret, reference, merchantParameters, signature))
        {
            return StoreResult<Empty>.Invalid("The notification signature is not valid.");
        }

        var order = await db.OnlineOrders.FirstOrDefaultAsync(o => o.PaymentReference == reference, cancellationToken);
        if (order is null)
        {
            return StoreResult<Empty>.NotFound("Order not found.");
        }

        if (!parameters.TryGetValue("Ds_Amount", out var amount) || amount != StoreCardPayments.AmountOf(order))
        {
            return StoreResult<Empty>.Invalid("The paid amount does not match the order.");
        }

        parameters.TryGetValue("Ds_Response", out var responseCode);
        if (order.Status is OnlineOrderStatus.Confirmed or OnlineOrderStatus.Fulfilled)
        {
            return StoreResult<Empty>.Ok(Empty.Value);
        }

        order.PaymentResponseCode = responseCode?[..Math.Min(8, responseCode.Length)];
        order.ModifiedAt = DateTime.UtcNow;
        if (!StoreCardPayments.IsAuthorized(responseCode))
        {
            await db.SaveChangesAsync(cancellationToken);
            return StoreResult<Empty>.Ok(Empty.Value);
        }

        // The money is taken from here on, whatever happens to the stock: PaidAt tells the tenant to refund if it cannot be confirmed.
        order.PaidAt = DateTime.UtcNow;
        if (order.Status == OnlineOrderStatus.Cancelled)
        {
            await db.SaveChangesAsync(cancellationToken);
            return StoreResult<Empty>.Conflict("The order was cancelled before the payment arrived; the payment must be refunded.");
        }

        parameters.TryGetValue("Ds_Merchant_Identifier", out var token);
        parameters.TryGetValue("Ds_Card_Brand", out var brand);
        parameters.TryGetValue("Ds_Card_Number", out var maskedNumber);
        parameters.TryGetValue("Ds_ExpiryDate", out var expiry);
        var existing = order.ShopCustomerId is { } customerId
            ? await db.ShopCustomerPaymentMethods.CountAsync(p => p.ShopCustomerId == customerId, cancellationToken)
            : 0;
        var alreadySaved = order.ShopCustomerId is { } owner && token is not null
            && await db.ShopCustomerPaymentMethods.AnyAsync(
                p => p.ShopCustomerId == owner && p.Provider == StoreCardPayments.RedsysProvider && p.ProviderToken == token, cancellationToken);
        if (!alreadySaved)
        {
            StoreCardPayments.SaveCard(db, order, StoreCardPayments.RedsysProvider, token, StoreCardPayments.BrandName(brand), maskedNumber, expiry, existing);
        }

        var confirmed = await StoreOrderLifecycle.ConfirmAsync(db, tenant, o => o.Id == order.Id, "card", cancellationToken);
        if (!confirmed.Succeeded)
        {
            await db.SaveChangesAsync(cancellationToken);
            return StoreResult<Empty>.Conflict($"The payment was received but the order could not be confirmed: {confirmed.Message}");
        }

        return StoreResult<Empty>.Ok(Empty.Value);
    }
}

public sealed class SimulateCardPaymentCommandHandler(OpplatDbContext db, StoreAccess access, IOptions<StorePaymentOptions> options)
    : IRequestHandler<SimulateCardPaymentCommand, StoreResult<OrderConfirmationDto>>
{
    public async Task<StoreResult<OrderConfirmationDto>> Handle(SimulateCardPaymentCommand command, CancellationToken cancellationToken)
    {
        if (access.TenantIdentifier is not { } tenant)
        {
            return StoreResult<OrderConfirmationDto>.NotFound("Store not found.");
        }

        var settings = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (settings is not { CardProvider: StoreCardProvider.Test } || !options.Value.AllowTestProvider)
        {
            return StoreResult<OrderConfirmationDto>.Conflict("The simulated payment is not enabled.");
        }

        var order = await db.OnlineOrders.FirstOrDefaultAsync(o => o.PublicToken == command.Token, cancellationToken);
        if (order is null)
        {
            return StoreResult<OrderConfirmationDto>.NotFound("Order not found.");
        }

        if (order.PaymentMethod != OnlinePaymentMethod.Card || order.Status != OnlineOrderStatus.PendingPayment || order.ReservedUntil <= DateTime.UtcNow)
        {
            return StoreResult<OrderConfirmationDto>.Conflict("This order can no longer be paid.");
        }

        if (!command.Approve)
        {
            order.PaymentResponseCode = "0190";
            order.ModifiedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return StoreResult<OrderConfirmationDto>.Ok(PlaceOnlineOrderCommandHandler.ToConfirmation(order, null));
        }

        order.PaymentResponseCode = "0000";
        order.PaidAt = DateTime.UtcNow;
        if (order.SaveCardOnPayment)
        {
            var existing = await db.ShopCustomerPaymentMethods.CountAsync(p => p.ShopCustomerId == order.ShopCustomerId, cancellationToken);
            var expiry = DateTime.UtcNow.AddYears(3);
            StoreCardPayments.SaveCard(
                db, order, StoreCardPayments.TestProvider, $"test-{Guid.NewGuid():N}", "visa", "************4242",
                $"{expiry.Year % 100:D2}{expiry.Month:D2}", existing);
        }

        var confirmed = await StoreOrderLifecycle.ConfirmAsync(db, tenant, o => o.Id == order.Id, "card-test", cancellationToken);
        if (!confirmed.Succeeded)
        {
            return StoreResult<OrderConfirmationDto>.Conflict(confirmed.Message);
        }

        return StoreResult<OrderConfirmationDto>.Ok(PlaceOnlineOrderCommandHandler.ToConfirmation(order, null));
    }
}

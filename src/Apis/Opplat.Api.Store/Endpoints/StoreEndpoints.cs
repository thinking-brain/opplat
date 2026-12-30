using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using Finbuckle.MultiTenant.Abstractions;
using Opplat.Domain.Models;
using Opplat.Api.Store.Auth;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Application.Features.Admin.AddOns;
using Opplat.Application.Features.Store;
using Microsoft.Extensions.Options;

namespace Opplat.Api.Store.Endpoints;

public sealed record StoreProductRequest(bool Published, string? Title, string? PublicDescription, int SortOrder, int? MaxPerOrder);

public sealed record SimulatePaymentRequest(bool Approve);

public static class StoreEndpoints
{
    public const string PublicPolicy = "store-public";
    public const string OrderPolicy = "store-orders";
    public const string AuthPolicy = "store-auth";

    /// <summary>Per-IP limits so anonymous storefront traffic cannot be used to burn a tenant's quota or the API.</summary>
    public static IServiceCollection AddStoreRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(PublicPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
            options.AddPolicy(OrderPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
            options.AddPolicy(AuthPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
        });
        return services;
    }

    public static void MapStoreEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapTenantAdminEndpoints(endpoints.MapGroup("/store").WithTags("Online store").RequireAuthorization("TenantAdminOnly"));
        MapPublicEndpoints(endpoints.MapGroup("/public/store").WithTags("Storefront").AllowAnonymous());
        endpoints.MapShopCustomerEndpoints();
    }

    private static void MapTenantAdminEndpoints(RouteGroupBuilder store)
    {
        store.MapGet("/settings", async ([FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new GetStoreSettingsQuery(), ct)));

        store.MapPut("/settings", async (StoreSettingsDto request, [FromServices] IMediator mediator, HttpContext http, CancellationToken ct) =>
            ToHttp(await mediator.Send(new UpsertStoreSettingsCommand(request, User(http)), ct)));

        store.MapGet("/catalog", async ([FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new ListStoreCatalogQuery(), ct)));

        store.MapPut("/products/{productForSaleId:guid}", async (
            Guid productForSaleId, StoreProductRequest request, [FromServices] IMediator mediator, HttpContext http, CancellationToken ct) =>
            ToHttp(await mediator.Send(new SetStoreProductCommand(
                productForSaleId, request.Published, request.Title, request.PublicDescription, request.SortOrder, request.MaxPerOrder, User(http)), ct)));

        store.MapPost("/products/{productForSaleId:guid}/images", async (
            Guid productForSaleId, IFormFile file, [FromForm] string? altText,
            [FromServices] IMediator mediator, [FromServices] IOptions<OnlineStoreOptions> options, HttpContext http, CancellationToken ct) =>
        {
            if (file.Length == 0 || file.Length > options.Value.MaxImageBytes)
            {
                return Results.BadRequest(new { error = $"The image must be smaller than {options.Value.MaxImageBytes / (1024 * 1024)} MB." });
            }

            await using var stream = file.OpenReadStream();
            using var buffer = new MemoryStream((int)file.Length);
            await stream.CopyToAsync(buffer, ct);
            return ToHttp(await mediator.Send(
                new UploadStoreProductImageCommand(productForSaleId, buffer.ToArray(), file.ContentType, altText, User(http)), ct));
        }).DisableAntiforgery();

        store.MapDelete("/images/{imageId:guid}", async (Guid imageId, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new DeleteStoreProductImageCommand(imageId), ct), noContent: true));

        store.MapGet("/orders", async ([FromQuery] string? status, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new ListStoreOrdersQuery(status), ct)));

        store.MapPost("/orders/{id:guid}/confirm-payment", async (Guid id, [FromServices] IMediator mediator, HttpContext http, CancellationToken ct) =>
            ToHttp(await mediator.Send(new ConfirmStoreOrderPaymentCommand(id, User(http)), ct)));

        store.MapPost("/orders/{id:guid}/fulfill", async (Guid id, [FromServices] IMediator mediator, HttpContext http, CancellationToken ct) =>
            ToHttp(await mediator.Send(new FulfillStoreOrderCommand(id, User(http)), ct)));

        store.MapPost("/orders/{id:guid}/cancel", async (Guid id, [FromServices] IMediator mediator, HttpContext http, CancellationToken ct) =>
            ToHttp(await mediator.Send(new CancelStoreOrderCommand(id, User(http)), ct)));
    }

    private static void MapPublicEndpoints(RouteGroupBuilder pub)
    {
        pub.RequireRateLimiting(PublicPolicy);

        // The storefront calls this once per page load, then sends X-Tenant-Identifier with every other call.
        pub.MapGet("/resolve", async ([FromQuery] string host, [FromServices] IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ResolveStoreHostQuery(host ?? string.Empty), ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        });

        pub.MapGet("/", async ([FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new GetPublicStoreQuery(), ct)));

        pub.MapGet("/products", async ([FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new ListPublicProductsQuery(), ct)));

        pub.MapGet("/products/{id:guid}", async (Guid id, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new GetPublicProductQuery(id), ct)));

        pub.MapPost("/orders", async (CheckoutRequest request, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
        {
            // Guests check out without a token; a signed-in shopper sends the storefront token to use saved data.
            var shopper = await OptionalShopperAsync(http);
            if (shopper.Rejected)
            {
                return ExpiredSession();
            }

            return ToHttp(await mediator.Send(new PlaceOnlineOrderCommand(request, shopper.CustomerId), ct));
        }).RequireRateLimiting(OrderPolicy);

        // Starts (or restarts) the card payment of a pending order; a signed-in shopper may pay with or save a card.
        pub.MapPost("/orders/{token}/pay", async (string token, PayOrderRequest request, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
        {
            var shopper = await OptionalShopperAsync(http);
            if (shopper.Rejected)
            {
                return ExpiredSession();
            }

            return ToHttp(await mediator.Send(new PayOnlineOrderCommand(token, request, shopper.CustomerId), ct));
        }).RequireRateLimiting(OrderPolicy);

        pub.MapPost("/orders/{token}/simulate-payment", async (string token, SimulatePaymentRequest request, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new SimulateCardPaymentCommand(token, request.Approve), ct)))
            .RequireRateLimiting(OrderPolicy);

        // Called by Redsys, not by a browser, so the tenant comes from the route instead of the X-Tenant-Identifier header.
        pub.MapPost("/webhooks/redsys/{tenant}", async (string tenant, HttpContext http, CancellationToken ct) =>
        {
            var tenants = http.RequestServices.GetRequiredService<IMultiTenantStore<AppTenantInfo>>();
            var info = await tenants.GetByIdentifierAsync(tenant);
            if (info is not { IsActive: true }
                || http.RequestServices.GetRequiredService<IMultiTenantContextAccessor<AppTenantInfo>>() is not IMultiTenantContextSetter setter
                || !http.Request.HasFormContentType)
            {
                return Results.NotFound();
            }

            setter.MultiTenantContext = new MultiTenantContext<AppTenantInfo>(info);
            var form = await http.Request.ReadFormAsync(ct);
            var fields = form.ToDictionary(pair => pair.Key, pair => pair.Value.ToString());
            var result = await http.RequestServices.GetRequiredService<IMediator>().Send(new RedsysNotificationCommand(fields), ct);

            // A processed notification must be answered with 200 even when the order needs manual follow-up, or Redsys keeps retrying.
            return result.Error switch
            {
                StoreErrorKind.None or StoreErrorKind.Conflict => Results.Ok(),
                StoreErrorKind.NotFound => Results.NotFound(),
                _ => Results.BadRequest()
            };
        });

        pub.MapGet("/orders/{token}", async (string token, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new GetPublicOrderQuery(token), ct)));

        // Served without touching the database: the storage key already contains the tenant folder.
        pub.MapGet("/images/{tenant}/{file}", async (string tenant, string file, [FromServices] IStoreImageStorage images, HttpContext http, CancellationToken ct) =>
        {
            var opened = await images.OpenReadAsync($"{tenant}/{file}", ct);
            if (opened is not { } image)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.File(image.Content, image.ContentType);
        });
    }

    internal static IResult ToHttp<T>(StoreResult<T> result, bool noContent = false)
    {
        if (result.Succeeded)
        {
            return noContent ? Results.NoContent() : Results.Ok(result.Data);
        }

        var body = new { error = result.Message };
        return result.Error switch
        {
            StoreErrorKind.NotFound => Results.NotFound(body),
            StoreErrorKind.Validation => Results.BadRequest(body),
            StoreErrorKind.Conflict => Results.Conflict(body),
            StoreErrorKind.PaymentFailed => Results.Json(body, statusCode: StatusCodes.Status402PaymentRequired),
            StoreErrorKind.NotEntitled => Results.Json(body, statusCode: StatusCodes.Status403Forbidden),
            StoreErrorKind.LimitReached => Results.Json(body, statusCode: StatusCodes.Status429TooManyRequests),
            StoreErrorKind.Unauthorized => Results.Json(body, statusCode: StatusCodes.Status401Unauthorized),
            _ => Results.BadRequest(body)
        };
    }

    private static string? User(HttpContext http) => http.User.Identity?.Name;

    private static IResult ExpiredSession() =>
        Results.Json(new { error = "Your session has expired. Sign in again." }, statusCode: StatusCodes.Status401Unauthorized);

    /// <summary>Reads the optional storefront token: no header means guest, an invalid one is rejected.</summary>
    private static async Task<(bool Rejected, Guid? CustomerId)> OptionalShopperAsync(HttpContext http)
    {
        if (!http.Request.Headers.ContainsKey(HeaderNames.Authorization))
        {
            return (false, null);
        }

        var auth = await http.AuthenticateAsync(ShopTokenKeys.Scheme);
        return auth.Succeeded ? (false, ShopCustomerEndpoints.CustomerId(auth.Principal)) : (true, null);
    }
}

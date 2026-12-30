using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Opplat.Api.Store.Auth;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Features.Store;

namespace Opplat.Api.Store.Endpoints;

public sealed record ShopSocialSignInRequest(string Provider, string IdToken, string? Nonce);

public static class ShopCustomerEndpoints
{
    public static void MapShopCustomerEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup("/public/store/auth").WithTags("Storefront accounts").AllowAnonymous();
        auth.RequireRateLimiting(StoreEndpoints.PublicPolicy);

        auth.MapGet("/providers", async ([FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new GetShopSocialProvidersQuery(), ct)));

        // The storefront signs in with the provider's own SDK and exchanges the ID token here for a storefront token.
        auth.MapPost("/social", async (ShopSocialSignInRequest request, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new ShopSocialSignInCommand(request.Provider, request.IdToken, request.Nonce), ct)))
            .RequireRateLimiting(StoreEndpoints.AuthPolicy);

        var me = endpoints.MapGroup("/public/store/me").WithTags("Storefront accounts").RequireAuthorization(ShopTokenKeys.Policy);
        me.RequireRateLimiting(StoreEndpoints.PublicPolicy);

        me.MapGet("/", async (HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new GetMyShopProfileQuery(CustomerId(http.User)), ct)));

        me.MapPut("/", async (ShopProfileInput request, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new UpdateMyShopProfileCommand(CustomerId(http.User), request), ct)));

        me.MapDelete("/", async (HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new DeleteMyShopAccountCommand(CustomerId(http.User)), ct), noContent: true));

        me.MapPut("/tax-profile", async (ShopTaxProfileDto request, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new SaveMyTaxProfileCommand(CustomerId(http.User), request), ct)));

        me.MapDelete("/tax-profile", async (HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new DeleteMyTaxProfileCommand(CustomerId(http.User)), ct)));

        me.MapPost("/addresses", async (ShopAddressInput request, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new SaveMyAddressCommand(CustomerId(http.User), null, request), ct)));

        me.MapPut("/addresses/{id:guid}", async (Guid id, ShopAddressInput request, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new SaveMyAddressCommand(CustomerId(http.User), id, request), ct)));

        me.MapDelete("/addresses/{id:guid}", async (Guid id, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new DeleteMyAddressCommand(CustomerId(http.User), id), ct), noContent: true));

        me.MapPost("/payment-methods", async (ShopPaymentMethodInput request, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new AddMyPaymentMethodCommand(CustomerId(http.User), request), ct)));

        me.MapPut("/payment-methods/{id:guid}/default", async (Guid id, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new SetDefaultMyPaymentMethodCommand(CustomerId(http.User), id), ct)));

        me.MapDelete("/payment-methods/{id:guid}", async (Guid id, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new DeleteMyPaymentMethodCommand(CustomerId(http.User), id), ct), noContent: true));

        me.MapGet("/orders", async (HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            StoreEndpoints.ToHttp(await mediator.Send(new ListMyShopOrdersQuery(CustomerId(http.User)), ct)));
    }

    /// <summary>The shopper id of the storefront token; <see cref="Guid.Empty"/> never matches a customer.</summary>
    internal static Guid CustomerId(ClaimsPrincipal? user) =>
        Guid.TryParse(user?.FindFirstValue("sub"), out var id) ? id : Guid.Empty;
}

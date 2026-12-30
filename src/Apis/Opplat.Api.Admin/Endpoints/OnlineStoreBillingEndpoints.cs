using Microsoft.AspNetCore.Mvc;
using Opplat.Application.Abstractions.Auth;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Features.Admin.AddOns;
using Opplat.Application.Features.Store;

namespace Opplat.Api.Admin.Endpoints;

public sealed record EnableOnlineStoreRequest(string TrafficPlanCode, string Subdomain);

public sealed record ChangeTrafficPlanRequest(string TrafficPlanCode);

public sealed record PurchaseDomainRequest(string Domain, string RegistrantEmail);

public sealed record AddOwnedDomainRequest(string Host);

/// <summary>Online-store add-on billing: plan, traffic tier, domain. Mounted under the tenant-admin /billing group.</summary>
public static class OnlineStoreBillingEndpoints
{
    public static void MapOnlineStoreBillingEndpoints(this RouteGroupBuilder billing)
    {
        var store = billing.MapGroup("/add-ons/online-store");

        store.MapGet("/", async (HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new GetOnlineStoreOverviewQuery(TenantId(http)), ct)))
            .WithSummary("Get the online-store add-on status, charges and usage");

        store.MapPost("/", async (EnableOnlineStoreRequest request, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new EnableOnlineStoreCommand(TenantId(http), request.TrafficPlanCode, request.Subdomain), ct)))
            .WithSummary("Enable the online store with a traffic plan and a free store address");

        store.MapPut("/traffic-plan", async (ChangeTrafficPlanRequest request, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new ChangeStoreTrafficPlanCommand(TenantId(http), request.TrafficPlanCode), ct)))
            .WithSummary("Change the traffic plan (upgrades are prorated, downgrades apply next cycle)");

        store.MapPost("/cancel", async (HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new CancelOnlineStoreCommand(TenantId(http)), ct)))
            .WithSummary("Cancel the online store at the end of the paid cycle");

        store.MapPost("/reactivate", async (HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new ReactivateOnlineStoreCommand(TenantId(http)), ct)))
            .WithSummary("Undo a pending cancellation or pay the outstanding charges of a suspended store");

        store.MapGet("/domains/search", async ([FromQuery] string name, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new SearchStoreDomainQuery(TenantId(http), name ?? string.Empty), ct)))
            .WithSummary("Search domains Opplat can register for the store, with the price billed to the client");

        store.MapPost("/domains/purchase", async (PurchaseDomainRequest request, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new PurchaseStoreDomainCommand(TenantId(http), request.Domain, request.RegistrantEmail), ct)))
            .WithSummary("Have Opplat register a domain and bill it to the client");

        store.MapPost("/domains", async (AddOwnedDomainRequest request, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new AddOwnedStoreDomainCommand(TenantId(http), request.Host), ct)))
            .WithSummary("Attach a domain the client already owns (DNS verification required)");

        store.MapPost("/domains/{domainId:guid}/verify", async (Guid domainId, HttpContext http, [FromServices] IMediator mediator, CancellationToken ct) =>
            ToHttp(await mediator.Send(new VerifyStoreDomainCommand(TenantId(http), domainId), ct)))
            .WithSummary("Check that a client-owned domain points to the storefront and activate it");
    }

    private static string TenantId(HttpContext httpContext) =>
        httpContext.Request.Headers["X-Tenant-Identifier"].FirstOrDefault()
        ?? httpContext.User.FindFirst(AuthClaimTypes.TenantIdentifier)?.Value
        ?? throw new InvalidOperationException("Tenant identifier is required.");

    private static IResult ToHttp<T>(StoreResult<T> result)
    {
        if (result.Succeeded)
        {
            return Results.Ok(result.Data);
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
            _ => Results.BadRequest(body)
        };
    }
}

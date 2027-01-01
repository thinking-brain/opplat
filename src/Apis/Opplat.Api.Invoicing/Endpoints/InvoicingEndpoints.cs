using Microsoft.AspNetCore.Mvc;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Dtos;
using Opplat.Application.Features.Invoicing.Common;
using Opplat.Application.Features.Invoicing.Invoices;
using Opplat.Application.Features.Invoicing.Onboarding;
using Opplat.Application.Features.Invoicing.Settings;
using Opplat.Application.Features.Invoicing.Verifactu;
using Opplat.Domain.Entities.Invoicing;

namespace Opplat.Api.Invoicing.Endpoints;

public static class InvoicingEndpoints
{
    public static void MapInvoicingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var invoices = endpoints.MapGroup("/invoices").WithTags("Invoicing");
        invoices.MapGet(string.Empty, async ([FromServices] IMediator mediator) =>
        {
            var result = await mediator.Send(new ListInvoicesQuery());
            return Results.Ok(result);
        }).RequireAuthorization();

        invoices.MapGet("/{id}", async (string id, [FromServices] IMediator mediator) =>
        {
            var result = await mediator.Send(new GetInvoiceQuery(id));
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).RequireAuthorization();

        invoices.MapPost(string.Empty, async (Invoice invoice, [FromServices] IMediator mediator, HttpContext httpContext) =>
        {
            var result = await mediator.Send(new CreateInvoiceCommand(invoice, GetCurrentUser(httpContext)));
            return BuildResponse(result);
        }).RequireAuthorization();

        invoices.MapPost("/{id}/issue", async (string id, [FromServices] IMediator mediator, HttpContext httpContext) =>
        {
            var result = await mediator.Send(new IssueInvoiceCommand(id, GetCurrentUser(httpContext)));
            return BuildResponse(result);
        }).RequireAuthorization();

        invoices.MapPost("/{id}/cancel", async (string id, [FromServices] IMediator mediator, HttpContext httpContext) =>
        {
            var result = await mediator.Send(new CancelInvoiceCommand(id, GetCurrentUser(httpContext)));
            return BuildResponse(result);
        }).RequireAuthorization();

        invoices.MapGet("/{id}/pdf", async (string id, [FromServices] IMediator mediator) =>
        {
            var pdfBytes = await mediator.Send(new GetInvoicePdfQuery(id));
            return pdfBytes is null
                ? Results.NotFound()
                : Results.File(pdfBytes, "application/pdf", $"Invoice_{id}.pdf");
        }).RequireAuthorization();

        invoices.MapPost("/{id}/send", async (string id, [FromQuery] string email, [FromServices] IMediator mediator, HttpContext httpContext) =>
        {
            var result = await mediator.Send(new SendInvoiceEmailCommand(id, email, GetCurrentUser(httpContext)));
            return BuildResponse(result);
        }).RequireAuthorization();

        invoices.MapPost("/{id}/resubmit", async (string id, [FromServices] IMediator mediator) =>
            BuildResponse(await mediator.Send(new ResubmitFiscalRecordCommand(id))))
            .RequireAuthorization();

        var settings = endpoints.MapGroup("/invoicing/settings").WithTags("Invoicing");

        settings.MapGet("/verifactu", async ([FromServices] IMediator mediator) =>
            Results.Ok(await mediator.Send(new GetVerifactuStatusQuery())))
            .RequireAuthorization("TenantAdminOnly");

        settings.MapPut("/verifactu/certificate", async (IFormFile file, [FromForm] string? password, [FromServices] IMediator mediator, CancellationToken cancellationToken) =>
        {
            if (file.Length > UploadVerifactuCertificateCommand.MaxBytes)
            {
                return BuildResponse(InvoiceCommandResult.From(false, UploadVerifactuCertificateCommand.SizeMessage));
            }

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, cancellationToken);
            return BuildResponse(await mediator.Send(
                new UploadVerifactuCertificateCommand(buffer.ToArray(), password ?? string.Empty), cancellationToken));
        }).RequireAuthorization("TenantAdminOnly").DisableAntiforgery();

        settings.MapDelete("/verifactu/certificate", async ([FromServices] IMediator mediator) =>
            BuildResponse(await mediator.Send(new DeleteVerifactuCertificateCommand())))
            .RequireAuthorization("TenantAdminOnly");

        settings.MapGet(string.Empty, async ([FromServices] IMediator mediator) =>
        {
            var result = await mediator.Send(new GetTenantFiscalSettingsQuery());
            return Results.Ok(result ?? TenantFiscalSettings.CreateEmpty());
        }).RequireAuthorization("TenantAdminOnly");

        settings.MapPut(string.Empty, async (TenantFiscalSettings settingsValue, [FromServices] IMediator mediator, HttpContext httpContext) =>
        {
            var result = await mediator.Send(new UpsertTenantFiscalSettingsCommand(settingsValue));
            return BuildResponse(result);
        }).RequireAuthorization("TenantAdminOnly");

        settings.MapGet("/logo", async ([FromServices] IMediator mediator) =>
        {
            var logo = await mediator.Send(new GetTenantLogoQuery());
            return logo is null ? Results.NotFound() : Results.File(logo.Content, logo.ContentType);
        }).RequireAuthorization("TenantAdminOnly");

        settings.MapPut("/logo", async (IFormFile file, [FromServices] IMediator mediator, CancellationToken cancellationToken) =>
        {
            if (file.Length > TenantLogoQueries.MaxBytes)
            {
                return BuildResponse(InvoiceCommandResult.From(false, TenantLogoQueries.TooLargeMessage));
            }

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, cancellationToken);
            return BuildResponse(await mediator.Send(new UploadTenantLogoCommand(buffer.ToArray()), cancellationToken));
        }).RequireAuthorization("TenantAdminOnly").DisableAntiforgery();

        settings.MapDelete("/logo", async ([FromServices] IMediator mediator) =>
            BuildResponse(await mediator.Send(new DeleteTenantLogoCommand())))
            .RequireAuthorization("TenantAdminOnly");

        var onboarding = endpoints.MapGroup("/onboarding").WithTags("Onboarding").RequireAuthorization("TenantAdminOnly");
        onboarding.MapGet(string.Empty, async ([FromServices] IMediator mediator) =>
            Results.Ok(await mediator.Send(new GetOnboardingQuery())));

        onboarding.MapPost("/steps/{step}", async (string step, OnboardingStepData data, [FromServices] IMediator mediator) =>
        {
            if (!OnboardingSteps.All.Contains(step))
            {
                return Results.NotFound();
            }

            var result = await mediator.Send(new CompleteOnboardingStepCommand(step, data));
            return result.Error is null
                ? Results.Ok(result.Status)
                : BuildResponse(InvoiceCommandResult.From(false, result.Error));
        });
    }

    private static IResult BuildResponse(InvoiceCommandResult result)
    {
        var response = new ResponseDto
        {
            Status = result.Succeeded,
            Message = result.Message,
            Errors = [.. result.Errors]
        };

        return result.Succeeded ? Results.Ok(response) : Results.BadRequest(response);
    }

    private static string? GetCurrentUser(HttpContext httpContext)
        => httpContext.User?.Identity?.Name;
}
using Microsoft.EntityFrameworkCore;
using Moq;
using Opplat.Application.Abstractions.Invoicing;
using Opplat.Application.Features.Invoicing.Onboarding;
using Opplat.Application.Features.Invoicing.Settings;
using Opplat.Application.Services;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Infrastructure.Persistance.Data;
using Opplat.Infrastructure.Services.Invoicing;

namespace Opplat.UnitTest.Invoicing;

public class BusinessProfileTests
{
    private const string ValidIban = "ES9121000418450200051332";

    // 1x1 transparent PNG.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private static OpplatDbContext CreateContext()
        => new(new DbContextOptionsBuilder<OpplatDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, tenantAccessor: null);

    private static TenantFiscalSettings Profile() => new()
    {
        LegalName = "Ana García",
        TaxId = "12345678Z",
        FiscalAddress = "Calle Mayor 1",
        DefaultSeries = "A"
    };

    private static Task<OnboardingStepResult> CompleteAsync(OpplatDbContext db, string step, OnboardingStepData? data = null)
        => new CompleteOnboardingStepCommandHandler(db).Handle(new CompleteOnboardingStepCommand(step, data ?? new()), default);

    private static async Task<bool> UpsertAsync(OpplatDbContext db, TenantFiscalSettings settings)
        => (await new UpsertTenantFiscalSettingsCommandHandler(db).Handle(new UpsertTenantFiscalSettingsCommand(settings), default)).Succeeded;

    [Fact]
    public async Task Upsert_SavesProfileFields_AndKeepsTheUploadedLogo()
    {
        await using var db = CreateContext();
        await new UploadTenantLogoCommandHandler(db).Handle(new UploadTenantLogoCommand(Png), default);
        var logoId = (await db.TenantFiscalSettings.SingleAsync()).LogoFileId;

        var update = Profile();
        update.Iban = "es91 2100 0418 4502 0005 1332";
        update.CompanyType = CompanyType.Autonomo;
        update.VatRegime = VatRegime.RecargoEquivalencia;
        update.IrpfMethod = IrpfMethod.Objective;
        update.TaxPeriodicity = TaxPeriodicity.Monthly;
        Assert.True(await UpsertAsync(db, update));

        var saved = await db.TenantFiscalSettings.SingleAsync();
        Assert.Equal(ValidIban, saved.Iban);
        Assert.Equal(CompanyType.Autonomo, saved.CompanyType);
        Assert.Equal(VatRegime.RecargoEquivalencia, saved.VatRegime);
        Assert.Equal(IrpfMethod.Objective, saved.IrpfMethod);
        Assert.Equal(TaxPeriodicity.Monthly, saved.TaxPeriodicity);
        Assert.NotNull(logoId);
        Assert.Equal(logoId, saved.LogoFileId);
    }

    [Theory]
    [InlineData("ES9121000418450200051333")] // wrong checksum
    [InlineData("ES91210004184502000513")] // too short for Spain
    [InlineData("not an iban")]
    public async Task Upsert_RejectsInvalidIban(string iban)
    {
        await using var db = CreateContext();
        var settings = Profile();
        settings.Iban = iban;

        Assert.False(await UpsertAsync(db, settings));
        Assert.Empty(db.TenantFiscalSettings);
    }

    [Fact]
    public async Task Upsert_DropsIrpfMethodForCompanies()
    {
        await using var db = CreateContext();
        var settings = Profile();
        settings.CompanyType = CompanyType.SociedadLimitada;
        settings.IrpfMethod = IrpfMethod.Direct;

        Assert.True(await UpsertAsync(db, settings));
        Assert.Null((await db.TenantFiscalSettings.SingleAsync()).IrpfMethod);
    }

    [Fact]
    public async Task Onboarding_SavesEachStep_AndResumesAtTheFirstPendingOne()
    {
        await using var db = CreateContext();

        await CompleteAsync(db, OnboardingSteps.LegalType, new(CompanyType: CompanyType.Autonomo));
        await CompleteAsync(db, OnboardingSteps.TaxId, new(LegalName: " Ana García ", TaxId: "12345678z"));

        var status = await new GetOnboardingQueryHandler(db).Handle(new GetOnboardingQuery(), default);
        Assert.Equal(2, status.CompletedCount);
        Assert.Equal(8, status.TotalCount);
        Assert.Equal(OnboardingSteps.Address, status.CurrentStep);
        var settings = await db.TenantFiscalSettings.SingleAsync();
        Assert.Equal("Ana García", settings.LegalName);
        Assert.Equal("12345678Z", settings.TaxId);

        await CompleteAsync(db, OnboardingSteps.Address, new(FiscalAddress: "Calle Mayor 1"));
        await CompleteAsync(db, OnboardingSteps.Vat, new(VatRegime: VatRegime.General, TaxPeriodicity: TaxPeriodicity.Quarterly));
        await CompleteAsync(db, OnboardingSteps.Irpf, new(IrpfMethod: IrpfMethod.Direct));
        await CompleteAsync(db, OnboardingSteps.Series, new(DefaultSeries: "f"));
        await CompleteAsync(db, OnboardingSteps.Logo);
        var last = await CompleteAsync(db, OnboardingSteps.Bank);

        Assert.True(last.Status!.IsComplete);
        Assert.Null(last.Status.CurrentStep);
        Assert.Equal("F", settings.DefaultSeries);
        Assert.Single(db.TenantOnboardingStates);
    }

    [Fact]
    public async Task Onboarding_SkipsIrpfForCompanies()
    {
        await using var db = CreateContext();

        var result = await CompleteAsync(db, OnboardingSteps.LegalType, new(CompanyType: CompanyType.SociedadLimitada));

        Assert.DoesNotContain(result.Status!.Steps, step => step.Key == OnboardingSteps.Irpf);
        Assert.Equal(7, result.Status.TotalCount);
        Assert.NotNull((await CompleteAsync(db, OnboardingSteps.Irpf, new(IrpfMethod: IrpfMethod.Direct))).Error);
    }

    [Fact]
    public async Task Onboarding_CountsDataAlreadyInTheProfile()
    {
        await using var db = CreateContext();
        Assert.True(await UpsertAsync(db, Profile()));

        var status = await new GetOnboardingQueryHandler(db).Handle(new GetOnboardingQuery(), default);

        Assert.Equal(
            [OnboardingSteps.TaxId, OnboardingSteps.Address, OnboardingSteps.Series],
            status.Steps.Where(step => step.Completed).Select(step => step.Key));
        Assert.Equal(OnboardingSteps.LegalType, status.CurrentStep);
    }

    [Theory]
    [InlineData(OnboardingSteps.LegalType)]
    [InlineData(OnboardingSteps.TaxId)]
    [InlineData(OnboardingSteps.Vat)]
    [InlineData(OnboardingSteps.Series)]
    public async Task Onboarding_RejectsAStepWithoutItsData(string step)
    {
        await using var db = CreateContext();

        var result = await CompleteAsync(db, step);

        Assert.NotNull(result.Error);
        Assert.Empty(db.TenantFiscalSettings);
        Assert.Empty(db.TenantOnboardingStates);
    }

    [Fact]
    public async Task Issuing_IsRefusedWhileTheWizardHasLeftTheProfileIncomplete()
    {
        await using var db = CreateContext();
        await CompleteAsync(db, OnboardingSteps.LegalType, new(CompanyType: CompanyType.Autonomo));
        var issuing = new InvoiceIssuingService(
            db, Mock.Of<IInvoiceCounterService>(), Mock.Of<IInvoiceFiscalizationProvider>(), Mock.Of<IInvoiceTypeResolver>());
        var invoice = new Invoice { Series = "A", FullNumber = string.Empty };

        var result = await issuing.IssueAsync(invoice, await db.TenantFiscalSettings.SingleAsync());

        Assert.False(result.Succeeded);
        Assert.Contains("business profile", result.Message);
        Assert.Equal(InvoiceStatus.Draft, invoice.Status);
    }

    [Fact]
    public async Task Logo_IsReplacedOnUpload_AndRejectsOtherFiles()
    {
        await using var db = CreateContext();
        var upload = new UploadTenantLogoCommandHandler(db);

        Assert.False((await upload.Handle(new UploadTenantLogoCommand("<svg/>"u8.ToArray()), default)).Succeeded);
        Assert.False((await upload.Handle(new UploadTenantLogoCommand(new byte[TenantLogoQueries.MaxBytes + 1]), default)).Succeeded);
        Assert.True((await upload.Handle(new UploadTenantLogoCommand(Png), default)).Succeeded);
        Assert.True((await upload.Handle(new UploadTenantLogoCommand(Png), default)).Succeeded);

        var logo = await db.TenantLogos.SingleAsync();
        Assert.Equal("image/png", logo.ContentType);
        Assert.Equal(logo.Id, (await db.TenantFiscalSettings.SingleAsync()).LogoFileId);

        await new DeleteTenantLogoCommandHandler(db).Handle(new DeleteTenantLogoCommand(), default);
        Assert.Empty(db.TenantLogos);
        Assert.Null((await db.TenantFiscalSettings.SingleAsync()).LogoFileId);
    }

    [Theory]
    [InlineData(InvoiceType.Full)]
    [InlineData(InvoiceType.Simplified)]
    public void Pdf_IncludesTheLogo_AndSurvivesADamagedOne(InvoiceType type)
    {
        var renderer = new InvoicePdfRenderer();
        var invoice = new Invoice { Series = "A", FullNumber = "A-000001", InvoiceType = type };
        var settings = Profile();
        settings.Iban = ValidIban;

        var withoutLogo = renderer.Render(invoice, settings);
        var withLogo = renderer.Render(invoice, settings, Png);
        var damaged = renderer.Render(invoice, settings, [0x89, 0x50, 0x4E, 0x47]);

        Assert.True(withLogo.Length > withoutLogo.Length);
        Assert.NotEmpty(damaged);
    }
}

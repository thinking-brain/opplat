using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opplat.Infrastructure.Persistance.Migrations.Main
{
    /// <inheritdoc />
    public partial class AddBusinessProfileAndOnboarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CompanyType",
                table: "TenantFiscalSettings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Iban",
                table: "TenantFiscalSettings",
                type: "character varying(34)",
                maxLength: 34,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IrpfMethod",
                table: "TenantFiscalSettings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LogoFileId",
                table: "TenantFiscalSettings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TaxPeriodicity",
                table: "TenantFiscalSettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "VatRegime",
                table: "TenantFiscalSettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "TenantLogos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ModifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ModifiedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Content = table.Column<byte[]>(type: "bytea", nullable: false),
                    ContentType = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantLogos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TenantOnboardingStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ModifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ModifiedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    CompletedSteps = table.Column<List<string>>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantOnboardingStates", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantLogos");

            migrationBuilder.DropTable(
                name: "TenantOnboardingStates");

            migrationBuilder.DropColumn(
                name: "CompanyType",
                table: "TenantFiscalSettings");

            migrationBuilder.DropColumn(
                name: "Iban",
                table: "TenantFiscalSettings");

            migrationBuilder.DropColumn(
                name: "IrpfMethod",
                table: "TenantFiscalSettings");

            migrationBuilder.DropColumn(
                name: "LogoFileId",
                table: "TenantFiscalSettings");

            migrationBuilder.DropColumn(
                name: "TaxPeriodicity",
                table: "TenantFiscalSettings");

            migrationBuilder.DropColumn(
                name: "VatRegime",
                table: "TenantFiscalSettings");
        }
    }
}

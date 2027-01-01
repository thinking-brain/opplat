using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opplat.Infrastructure.Persistance.Migrations.Main
{
    /// <inheritdoc />
    public partial class AddVerifactuSubmission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AeatErrorCode",
                table: "InvoiceFiscalRecords",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RecordType",
                table: "InvoiceFiscalRecords",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "ResubmittedAfterRejection",
                table: "InvoiceFiscalRecords",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "VerifactuChannels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ModifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ModifiedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ProtectedCertificate = table.Column<string>(type: "text", nullable: true),
                    CertificateSubject = table.Column<string>(type: "text", nullable: true),
                    CertificateThumbprint = table.Column<string>(type: "text", nullable: true),
                    CertificateExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NextSubmissionAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VerifactuChannels", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VerifactuChannels");

            migrationBuilder.DropColumn(
                name: "AeatErrorCode",
                table: "InvoiceFiscalRecords");

            migrationBuilder.DropColumn(
                name: "RecordType",
                table: "InvoiceFiscalRecords");

            migrationBuilder.DropColumn(
                name: "ResubmittedAfterRejection",
                table: "InvoiceFiscalRecords");
        }
    }
}

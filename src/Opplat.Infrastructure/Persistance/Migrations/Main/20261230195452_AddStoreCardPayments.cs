using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Opplat.Infrastructure.Persistance.Migrations.Main
{
    /// <inheritdoc />
    public partial class AddStoreCardPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CardProvider",
                table: "StoreSettings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "RedsysMerchantCode",
                table: "StoreSettings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RedsysProduction",
                table: "StoreSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "RedsysSecretProtected",
                table: "StoreSettings",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RedsysTerminal",
                table: "StoreSettings",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaidAt",
                table: "OnlineOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaymentAttempts",
                table: "OnlineOrders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PaymentReference",
                table: "OnlineOrders",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentResponseCode",
                table: "OnlineOrders",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SaveCardOnPayment",
                table: "OnlineOrders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_OnlineOrders_PaymentReference",
                table: "OnlineOrders",
                column: "PaymentReference",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OnlineOrders_PaymentReference",
                table: "OnlineOrders");

            migrationBuilder.DropColumn(
                name: "CardProvider",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "RedsysMerchantCode",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "RedsysProduction",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "RedsysSecretProtected",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "RedsysTerminal",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "OnlineOrders");

            migrationBuilder.DropColumn(
                name: "PaymentAttempts",
                table: "OnlineOrders");

            migrationBuilder.DropColumn(
                name: "PaymentReference",
                table: "OnlineOrders");

            migrationBuilder.DropColumn(
                name: "PaymentResponseCode",
                table: "OnlineOrders");

            migrationBuilder.DropColumn(
                name: "SaveCardOnPayment",
                table: "OnlineOrders");
        }
    }
}

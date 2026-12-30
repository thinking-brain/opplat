using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Opplat.Infrastructure.Persistance.Migrations.Administration
{
    /// <inheritdoc />
    public partial class AddOnlineStoreAddOn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "plan_add_ons",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ModifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ModifiedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    MonthlyPrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_plan_add_ons", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "store_traffic_plans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ModifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ModifiedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    MonthlyPrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    MaxMonthlyPageViews = table.Column<long>(type: "bigint", nullable: false),
                    MaxMonthlyOrders = table.Column<int>(type: "integer", nullable: false),
                    MaxImageStorageGb = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    HardCap = table.Column<bool>(type: "boolean", nullable: false),
                    OverageBlockViews = table.Column<int>(type: "integer", nullable: false),
                    OverageBlockPrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    OverageCapMultiplier = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    ShowPoweredByBadge = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_store_traffic_plans", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "tenant_add_on_charges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ModifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ModifiedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Description = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    PeriodStart = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PeriodEnd = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SubscriptionInvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    RelatedEntityId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReferenceKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_add_on_charges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tenant_add_on_charges_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tenant_store_domains",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ModifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ModifiedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Host = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                    Mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IsPrimary = table.Column<bool>(type: "boolean", nullable: false),
                    VerifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RegistrarReference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    RegistrarYearlyCost = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    ClientYearlyPrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AutoRenew = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_store_domains", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tenant_store_domains_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tenant_store_usage",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ModifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ModifiedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CycleStart = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PageViews = table.Column<long>(type: "bigint", nullable: false),
                    Orders = table.Column<int>(type: "integer", nullable: false),
                    OverageBilled = table.Column<bool>(type: "boolean", nullable: false),
                    LimitNotified80 = table.Column<bool>(type: "boolean", nullable: false),
                    LimitNotified100 = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_store_usage", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tenant_store_usage_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tenant_add_ons",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ModifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ModifiedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AddOnId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    EnabledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CancelledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelAtCycleEnd = table.Column<bool>(type: "boolean", nullable: false),
                    CurrentCycleStart = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    NextChargeDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TrafficPlanId = table.Column<Guid>(type: "uuid", nullable: true),
                    PendingTrafficPlanId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChargeRetryCount = table.Column<int>(type: "integer", nullable: false),
                    NextCollectionAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SuspendedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_add_ons", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tenant_add_ons_plan_add_ons_AddOnId",
                        column: x => x.AddOnId,
                        principalTable: "plan_add_ons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tenant_add_ons_store_traffic_plans_PendingTrafficPlanId",
                        column: x => x.PendingTrafficPlanId,
                        principalTable: "store_traffic_plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tenant_add_ons_store_traffic_plans_TrafficPlanId",
                        column: x => x.TrafficPlanId,
                        principalTable: "store_traffic_plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tenant_add_ons_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "plan_add_ons",
                columns: new[] { "Id", "Code", "CreatedAt", "CreatedBy", "Currency", "Description", "IsActive", "ModifiedAt", "ModifiedBy", "MonthlyPrice", "Name" },
                values: new object[] { new Guid("00000000-0000-0000-0000-0000000000a1"), "online-store", new DateTime(2026, 10, 26, 0, 0, 0, 0, DateTimeKind.Utc), null, "EUR", "Public storefront integrated with products and inventory.", true, new DateTime(2026, 10, 26, 0, 0, 0, 0, DateTimeKind.Utc), null, 0m, "Online store" });

            migrationBuilder.InsertData(
                table: "store_traffic_plans",
                columns: new[] { "Id", "Code", "CreatedAt", "CreatedBy", "Currency", "Description", "HardCap", "IsActive", "MaxImageStorageGb", "MaxMonthlyOrders", "MaxMonthlyPageViews", "ModifiedAt", "ModifiedBy", "MonthlyPrice", "Name", "OverageBlockPrice", "OverageBlockViews", "OverageCapMultiplier", "ShowPoweredByBadge", "SortOrder" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-0000000000b1"), "free", new DateTime(2026, 10, 26, 0, 0, 0, 0, DateTimeKind.Utc), null, "EUR", "No extra cost. Store pauses when the monthly limits are reached.", true, true, 1m, 50, 2000L, new DateTime(2026, 10, 26, 0, 0, 0, 0, DateTimeKind.Utc), null, 0m, "Free", 0m, 0, 3m, true, 1 },
                    { new Guid("00000000-0000-0000-0000-0000000000b2"), "starter", new DateTime(2026, 10, 26, 0, 0, 0, 0, DateTimeKind.Utc), null, "EUR", "Small shops with regular visitors.", false, true, 5m, 300, 20000L, new DateTime(2026, 10, 26, 0, 0, 0, 0, DateTimeKind.Utc), null, 9m, "Starter", 1.50m, 10000, 3m, false, 2 },
                    { new Guid("00000000-0000-0000-0000-0000000000b3"), "growth", new DateTime(2026, 10, 26, 0, 0, 0, 0, DateTimeKind.Utc), null, "EUR", "Growing shops and seasonal campaigns.", false, true, 20m, 1500, 100000L, new DateTime(2026, 10, 26, 0, 0, 0, 0, DateTimeKind.Utc), null, 29m, "Growth", 1.20m, 10000, 3m, false, 3 },
                    { new Guid("00000000-0000-0000-0000-0000000000b4"), "scale", new DateTime(2026, 10, 26, 0, 0, 0, 0, DateTimeKind.Utc), null, "EUR", "High-traffic shops with unlimited orders.", false, true, 100m, 0, 500000L, new DateTime(2026, 10, 26, 0, 0, 0, 0, DateTimeKind.Utc), null, 79m, "Scale", 1.00m, 10000, 3m, false, 4 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_plan_add_ons_Code",
                table: "plan_add_ons",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_store_traffic_plans_Code",
                table: "store_traffic_plans",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenant_add_on_charges_ReferenceKey",
                table: "tenant_add_on_charges",
                column: "ReferenceKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenant_add_on_charges_TenantId_Status",
                table: "tenant_add_on_charges",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_add_ons_AddOnId",
                table: "tenant_add_ons",
                column: "AddOnId");

            migrationBuilder.CreateIndex(
                name: "IX_tenant_add_ons_NextChargeDate",
                table: "tenant_add_ons",
                column: "NextChargeDate");

            migrationBuilder.CreateIndex(
                name: "IX_tenant_add_ons_PendingTrafficPlanId",
                table: "tenant_add_ons",
                column: "PendingTrafficPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_tenant_add_ons_TenantId_AddOnId",
                table: "tenant_add_ons",
                columns: new[] { "TenantId", "AddOnId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenant_add_ons_TrafficPlanId",
                table: "tenant_add_ons",
                column: "TrafficPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_tenant_store_domains_Host",
                table: "tenant_store_domains",
                column: "Host",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenant_store_domains_TenantId",
                table: "tenant_store_domains",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_tenant_store_usage_TenantId_CycleStart",
                table: "tenant_store_usage",
                columns: new[] { "TenantId", "CycleStart" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenant_add_on_charges");

            migrationBuilder.DropTable(
                name: "tenant_add_ons");

            migrationBuilder.DropTable(
                name: "tenant_store_domains");

            migrationBuilder.DropTable(
                name: "tenant_store_usage");

            migrationBuilder.DropTable(
                name: "plan_add_ons");

            migrationBuilder.DropTable(
                name: "store_traffic_plans");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Pontua.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddAsaasPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "payment_id",
                table: "plan_changes",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "blocked_at",
                table: "company_subscriptions",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "blocked_payment_id",
                table: "company_subscriptions",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "payment_method",
                table: "company_subscriptions",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_subscription_id",
                table: "company_subscriptions",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "company_billing_profiles",
                columns: table => new
                {
                    company_billing_profile_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    cpf_cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    email = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    asaas_customer_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    updated_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')"),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')")
                },
                constraints: table =>
                {
                    table.PrimaryKey("company_billing_profiles_pkey", x => x.company_billing_profile_id);
                    table.ForeignKey(
                        name: "fk_company_company_billing_profile",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "company_id");
                    table.ForeignKey(
                        name: "fk_user_company_billing_profile",
                        column: x => x.updated_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "payment_webhook_events",
                columns: table => new
                {
                    payment_webhook_event_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    provider_event_id = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    @event = table.Column<string>(name: "event", type: "character varying(60)", maxLength: 60, nullable: false),
                    provider_payment_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    received_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    processed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("payment_webhook_events_pkey", x => x.payment_webhook_event_id);
                });

            migrationBuilder.CreateTable(
                name: "payments",
                columns: table => new
                {
                    payment_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<short>(type: "smallint", nullable: false),
                    plan = table.Column<short>(type: "smallint", nullable: false),
                    billing_period = table.Column<short>(type: "smallint", nullable: false),
                    amount_cents = table.Column<int>(type: "integer", nullable: false),
                    method = table.Column<short>(type: "smallint", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    provider_payment_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    provider_subscription_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    invoice_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    bank_slip_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    period_start = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    period_end = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    failure_reason = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                    last_synced_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    confirmed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    canceled_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    refunded_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')"),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')")
                },
                constraints: table =>
                {
                    table.PrimaryKey("payments_pkey", x => x.payment_id);
                    table.ForeignKey(
                        name: "fk_company_payment",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "company_id");
                    table.ForeignKey(
                        name: "fk_user_payment",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_plan_changes_payment_id",
                table: "plan_changes",
                column: "payment_id",
                filter: "payment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_company_subscriptions_blocked_payment_id",
                table: "company_subscriptions",
                column: "blocked_payment_id",
                filter: "blocked_payment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_company_billing_profiles_company_id",
                table: "company_billing_profiles",
                column: "company_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_company_billing_profiles_updated_by_user_id",
                table: "company_billing_profiles",
                column: "updated_by_user_id",
                filter: "updated_by_user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_payment_webhook_events_provider_event_id",
                table: "payment_webhook_events",
                column: "provider_event_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_payments_company_created_at",
                table: "payments",
                columns: new[] { "company_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_payments_company_pending_change",
                table: "payments",
                column: "company_id",
                unique: true,
                filter: "kind IN (1, 2) AND status = 1");

            migrationBuilder.CreateIndex(
                name: "ix_payments_created_by_user_id",
                table: "payments",
                column: "created_by_user_id",
                filter: "created_by_user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_payments_provider_payment_id",
                table: "payments",
                column: "provider_payment_id",
                unique: true,
                filter: "provider_payment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_payments_provider_subscription_id",
                table: "payments",
                column: "provider_subscription_id",
                filter: "provider_subscription_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_payment_company_subscription_blocked",
                table: "company_subscriptions",
                column: "blocked_payment_id",
                principalTable: "payments",
                principalColumn: "payment_id");

            migrationBuilder.AddForeignKey(
                name: "fk_payment_plan_change",
                table: "plan_changes",
                column: "payment_id",
                principalTable: "payments",
                principalColumn: "payment_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_payment_company_subscription_blocked",
                table: "company_subscriptions");

            migrationBuilder.DropForeignKey(
                name: "fk_payment_plan_change",
                table: "plan_changes");

            migrationBuilder.DropTable(
                name: "company_billing_profiles");

            migrationBuilder.DropTable(
                name: "payment_webhook_events");

            migrationBuilder.DropTable(
                name: "payments");

            migrationBuilder.DropIndex(
                name: "ix_plan_changes_payment_id",
                table: "plan_changes");

            migrationBuilder.DropIndex(
                name: "ix_company_subscriptions_blocked_payment_id",
                table: "company_subscriptions");

            migrationBuilder.DropColumn(
                name: "payment_id",
                table: "plan_changes");

            migrationBuilder.DropColumn(
                name: "blocked_at",
                table: "company_subscriptions");

            migrationBuilder.DropColumn(
                name: "blocked_payment_id",
                table: "company_subscriptions");

            migrationBuilder.DropColumn(
                name: "payment_method",
                table: "company_subscriptions");

            migrationBuilder.DropColumn(
                name: "provider_subscription_id",
                table: "company_subscriptions");
        }
    }
}

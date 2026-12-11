using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Pontua.Infra.Migrations
{
    /// <summary>
    /// 008 (data-model.md): alinha o pagamento ao padrão da skill — cartão salvo, rodadas de conciliação, valores de
    /// pró-rata, cartão e aplicação única nas cobranças, coluna neutra do cliente no provedor e sem URLs do provedor.
    /// </summary>
    public partial class AlignPaymentsWithStandard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "bank_slip_url",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "invoice_url",
                table: "payments");

            migrationBuilder.RenameColumn(
                name: "asaas_customer_id",
                table: "company_billing_profiles",
                newName: "provider_customer_id");

            migrationBuilder.AddColumn<DateTime>(
                name: "applied_at",
                table: "payments",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "card_brand",
                table: "payments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "card_last4",
                table: "payments",
                type: "character(4)",
                fixedLength: true,
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "list_amount_cents",
                table: "payments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "paid_with_saved_card",
                table: "payments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "proration_credit_cents",
                table: "payments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "saved_card_on_payment",
                table: "payments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Migração de dados (data-model.md): nada se perde. Cobranças anteriores têm o preço cheio igual ao cobrado; as
            // confirmadas já foram aplicadas (applied_at = confirmed_at). Status 2 = Confirmed.
            migrationBuilder.Sql("UPDATE payments SET list_amount_cents = amount_cents;");
            migrationBuilder.Sql("UPDATE payments SET applied_at = confirmed_at WHERE status = 2 AND confirmed_at IS NOT NULL;");

            migrationBuilder.AddColumn<short>(
                name: "outcome",
                table: "payment_webhook_events",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<string>(
                name: "card_brand",
                table: "company_subscriptions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "card_last4",
                table: "company_subscriptions",
                type: "character(4)",
                fixedLength: true,
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "full_amount_cents",
                table: "company_subscriptions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "provider_cancel_pending_at",
                table: "company_subscriptions",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "provider_notifications_disabled_at",
                table: "company_billing_profiles",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "company_saved_cards",
                columns: table => new
                {
                    company_saved_card_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    provider_customer_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    token_encrypted = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    brand = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    last4 = table.Column<string>(type: "character(4)", fixedLength: true, maxLength: 4, nullable: false),
                    saved_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    source_payment_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')"),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')")
                },
                constraints: table =>
                {
                    table.PrimaryKey("company_saved_cards_pkey", x => x.company_saved_card_id);
                    table.ForeignKey(
                        name: "fk_company_company_saved_card",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "company_id");
                    table.ForeignKey(
                        name: "fk_payment_company_saved_card",
                        column: x => x.source_payment_id,
                        principalTable: "payments",
                        principalColumn: "payment_id");
                    table.ForeignKey(
                        name: "fk_user_company_saved_card",
                        column: x => x.saved_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "payment_reconciliation_runs",
                columns: table => new
                {
                    payment_reconciliation_run_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    kind = table.Column<short>(type: "smallint", nullable: false),
                    run_date = table.Column<DateOnly>(type: "date", nullable: true),
                    started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    finished_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    items_checked = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    items_changed = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    items_failed = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("payment_reconciliation_runs_pkey", x => x.payment_reconciliation_run_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_company_saved_cards_company_id",
                table: "company_saved_cards",
                column: "company_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_company_saved_cards_saved_by_user_id",
                table: "company_saved_cards",
                column: "saved_by_user_id",
                filter: "saved_by_user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_company_saved_cards_source_payment_id",
                table: "company_saved_cards",
                column: "source_payment_id",
                filter: "source_payment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_payment_reconciliation_runs_daily_date",
                table: "payment_reconciliation_runs",
                column: "run_date",
                unique: true,
                filter: "kind = 2");

            migrationBuilder.CreateIndex(
                name: "ix_payment_reconciliation_runs_kind_started_at",
                table: "payment_reconciliation_runs",
                columns: new[] { "kind", "started_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "company_saved_cards");

            migrationBuilder.DropTable(
                name: "payment_reconciliation_runs");

            migrationBuilder.DropColumn(
                name: "applied_at",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "card_brand",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "card_last4",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "list_amount_cents",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "paid_with_saved_card",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "proration_credit_cents",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "saved_card_on_payment",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "outcome",
                table: "payment_webhook_events");

            migrationBuilder.DropColumn(
                name: "card_brand",
                table: "company_subscriptions");

            migrationBuilder.DropColumn(
                name: "card_last4",
                table: "company_subscriptions");

            migrationBuilder.DropColumn(
                name: "full_amount_cents",
                table: "company_subscriptions");

            migrationBuilder.DropColumn(
                name: "provider_cancel_pending_at",
                table: "company_subscriptions");

            migrationBuilder.DropColumn(
                name: "provider_notifications_disabled_at",
                table: "company_billing_profiles");

            migrationBuilder.RenameColumn(
                name: "provider_customer_id",
                table: "company_billing_profiles",
                newName: "asaas_customer_id");

            migrationBuilder.AddColumn<string>(
                name: "bank_slip_url",
                table: "payments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "invoice_url",
                table: "payments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }
    }
}

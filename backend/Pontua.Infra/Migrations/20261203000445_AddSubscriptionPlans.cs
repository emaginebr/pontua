using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Pontua.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "max_uses",
                table: "invitations",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "company_subscriptions",
                columns: table => new
                {
                    company_subscription_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    plan = table.Column<short>(type: "smallint", nullable: false),
                    billing_period = table.Column<short>(type: "smallint", nullable: true),
                    current_period_start = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    current_period_end = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    scheduled_plan = table.Column<short>(type: "smallint", nullable: true),
                    scheduled_billing_period = table.Column<short>(type: "smallint", nullable: true),
                    scheduled_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    scheduled_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')"),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')")
                },
                constraints: table =>
                {
                    table.PrimaryKey("company_subscriptions_pkey", x => x.company_subscription_id);
                    table.ForeignKey(
                        name: "fk_company_company_subscription",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "company_id");
                    table.ForeignKey(
                        name: "fk_user_company_subscription_scheduled",
                        column: x => x.scheduled_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "plan_changes",
                columns: table => new
                {
                    plan_change_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<short>(type: "smallint", nullable: false),
                    from_plan = table.Column<short>(type: "smallint", nullable: true),
                    from_billing_period = table.Column<short>(type: "smallint", nullable: true),
                    to_plan = table.Column<short>(type: "smallint", nullable: false),
                    to_billing_period = table.Column<short>(type: "smallint", nullable: true),
                    amount_cents = table.Column<int>(type: "integer", nullable: false),
                    payment_result = table.Column<short>(type: "smallint", nullable: false),
                    payment_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    changed_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')")
                },
                constraints: table =>
                {
                    table.PrimaryKey("plan_changes_pkey", x => x.plan_change_id);
                    table.ForeignKey(
                        name: "fk_company_plan_change",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "company_id");
                    table.ForeignKey(
                        name: "fk_user_plan_change",
                        column: x => x.changed_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            // Carga dos dados (data-model.md › Migração de dados, FR-003): toda empresa existente começa no Grátis,
            // com o registro Initial no histórico (automático: sem changed_by_user_id).
            migrationBuilder.Sql(@"
INSERT INTO company_subscriptions (company_id, plan, billing_period, current_period_start, current_period_end,
                                   created_at, updated_at)
SELECT c.company_id, 0, NULL, now() at time zone 'utc', NULL, now() at time zone 'utc', now() at time zone 'utc'
FROM companies c
WHERE NOT EXISTS (SELECT 1 FROM company_subscriptions s WHERE s.company_id = c.company_id);

INSERT INTO plan_changes (company_id, kind, from_plan, from_billing_period, to_plan, to_billing_period,
                          amount_cents, payment_result, created_at)
SELECT c.company_id, 0, NULL, NULL, 0, NULL, 0, 0, now() at time zone 'utc'
FROM companies c;");

            // Convites (R-05): ativos reservam 1 vaga e continuam valendo para mais uma pessoa; revogados/expirados
            // ficam com o que já foi usado (mínimo 1). Limitado a 500 pela regra do check abaixo.
            migrationBuilder.Sql(@"
UPDATE invitations
SET max_uses = LEAST(500, CASE
        WHEN revoked_at IS NULL AND expires_at > (now() at time zone 'utc') THEN accepted_count + 1
        ELSE GREATEST(accepted_count, 1)
    END);");

            migrationBuilder.AddCheckConstraint(
                name: "invitations_max_uses_ck",
                table: "invitations",
                sql: "max_uses BETWEEN 1 AND 500");

            migrationBuilder.CreateIndex(
                name: "ix_company_subscriptions_company_id",
                table: "company_subscriptions",
                column: "company_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_company_subscriptions_scheduled_by_user_id",
                table: "company_subscriptions",
                column: "scheduled_by_user_id",
                filter: "scheduled_by_user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_plan_changes_changed_by_user_id",
                table: "plan_changes",
                column: "changed_by_user_id",
                filter: "changed_by_user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_plan_changes_company_created_at",
                table: "plan_changes",
                columns: new[] { "company_id", "created_at" },
                descending: new[] { false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "company_subscriptions");

            migrationBuilder.DropTable(
                name: "plan_changes");

            migrationBuilder.DropCheckConstraint(
                name: "invitations_max_uses_ck",
                table: "invitations");

            migrationBuilder.DropColumn(
                name: "max_uses",
                table: "invitations");
        }
    }
}

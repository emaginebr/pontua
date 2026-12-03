using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pontua.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddPlanChangeEffectiveAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "effective_at",
                table: "plan_changes",
                type: "timestamp without time zone",
                nullable: true);

            // Melhor esforço para os DowngradeScheduled (kind = 3) já gravados: quando a empresa ainda tem troca agendada,
            // a data em que ela vale é o current_period_end atual. Só registros do período vigente (os de períodos
            // anteriores tinham outro fim de período); os demais ficam nulos.
            migrationBuilder.Sql(@"
UPDATE plan_changes pc
SET effective_at = s.current_period_end
FROM company_subscriptions s
WHERE s.company_id = pc.company_id
  AND pc.kind = 3
  AND pc.effective_at IS NULL
  AND s.scheduled_plan IS NOT NULL
  AND s.current_period_end IS NOT NULL
  AND pc.created_at >= s.current_period_start;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "effective_at",
                table: "plan_changes");
        }
    }
}

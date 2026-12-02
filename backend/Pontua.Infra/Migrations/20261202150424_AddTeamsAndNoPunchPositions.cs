using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Pontua.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddTeamsAndNoPunchPositions : Migration
    {
        private const string MARK_MIGRATION_NOTICE_SQL = @"
UPDATE companies SET teams_migration_notice = true
WHERE company_id IN (
    SELECT DISTINCT m.company_id
    FROM manager_positions mp
    JOIN members m ON m.member_id = mp.member_id
);";

        private const string TEAMS_COMPANY_NAME_INDEX_UP_SQL =
            "CREATE UNIQUE INDEX ix_teams_company_name ON teams (company_id, lower(name)) WHERE deleted_at IS NULL;";

        private const string TEAMS_COMPANY_NAME_INDEX_DOWN_SQL = "DROP INDEX IF EXISTS ix_teams_company_name;";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "teams_migration_notice",
                table: "companies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // R-05: empresas que usavam gestores por cargo recebem o aviso ANTES de a tabela e a coluna serem removidas.
            migrationBuilder.Sql(MARK_MIGRATION_NOTICE_SQL);

            migrationBuilder.DropTable(
                name: "manager_positions");

            migrationBuilder.DropColumn(
                name: "is_manager",
                table: "members");

            migrationBuilder.AddColumn<bool>(
                name: "records_punches",
                table: "schedules",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<long>(
                name: "team_id",
                table: "invitations",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "teams",
                columns: table => new
                {
                    team_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    created_by_user_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')"),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')"),
                    deleted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    deleted_by_user_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("teams_pkey", x => x.team_id);
                    table.ForeignKey(
                        name: "fk_company_team",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "company_id");
                    table.ForeignKey(
                        name: "fk_user_team",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "fk_user_team_deleted",
                        column: x => x.deleted_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "team_managers",
                columns: table => new
                {
                    team_manager_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    team_id = table.Column<long>(type: "bigint", nullable: false),
                    member_id = table.Column<long>(type: "bigint", nullable: false),
                    assigned_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')"),
                    assigned_by_user_id = table.Column<long>(type: "bigint", nullable: false),
                    removed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    removed_by_user_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("team_managers_pkey", x => x.team_manager_id);
                    table.ForeignKey(
                        name: "fk_member_team_manager",
                        column: x => x.member_id,
                        principalTable: "members",
                        principalColumn: "member_id");
                    table.ForeignKey(
                        name: "fk_team_team_manager",
                        column: x => x.team_id,
                        principalTable: "teams",
                        principalColumn: "team_id");
                    table.ForeignKey(
                        name: "fk_user_team_manager",
                        column: x => x.assigned_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "fk_user_team_manager_removed",
                        column: x => x.removed_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "team_members",
                columns: table => new
                {
                    team_member_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    team_id = table.Column<long>(type: "bigint", nullable: false),
                    member_id = table.Column<long>(type: "bigint", nullable: false),
                    added_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')"),
                    added_by_user_id = table.Column<long>(type: "bigint", nullable: false),
                    removed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    removed_by_user_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("team_members_pkey", x => x.team_member_id);
                    table.ForeignKey(
                        name: "fk_member_team_member",
                        column: x => x.member_id,
                        principalTable: "members",
                        principalColumn: "member_id");
                    table.ForeignKey(
                        name: "fk_team_team_member",
                        column: x => x.team_id,
                        principalTable: "teams",
                        principalColumn: "team_id");
                    table.ForeignKey(
                        name: "fk_user_team_member",
                        column: x => x.added_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "fk_user_team_member_removed",
                        column: x => x.removed_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.AddCheckConstraint(
                name: "schedules_records_punches_ck",
                table: "schedules",
                sql: "records_punches OR position_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "schedules_weekly_minutes_ck",
                table: "schedules",
                sql: "inherits_position OR (records_punches AND weekly_minutes BETWEEN 1 AND 10080) OR (NOT records_punches AND weekly_minutes = 0)");

            migrationBuilder.CreateIndex(
                name: "ix_invitations_team_id",
                table: "invitations",
                column: "team_id",
                filter: "team_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_team_managers_active",
                table: "team_managers",
                columns: new[] { "team_id", "member_id" },
                unique: true,
                filter: "removed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_team_managers_assigned_by_user_id",
                table: "team_managers",
                column: "assigned_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_team_managers_member",
                table: "team_managers",
                column: "member_id",
                filter: "removed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_team_managers_removed_by_user_id",
                table: "team_managers",
                column: "removed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_team_members_active",
                table: "team_members",
                columns: new[] { "team_id", "member_id" },
                unique: true,
                filter: "removed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_team_members_added_by_user_id",
                table: "team_members",
                column: "added_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_team_members_member",
                table: "team_members",
                column: "member_id",
                filter: "removed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_team_members_removed_by_user_id",
                table: "team_members",
                column: "removed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_teams_company_id",
                table: "teams",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_teams_created_by_user_id",
                table: "teams",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_teams_deleted_by_user_id",
                table: "teams",
                column: "deleted_by_user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_team_invitation",
                table: "invitations",
                column: "team_id",
                principalTable: "teams",
                principalColumn: "team_id");

            // FR-005: nome único por empresa, sem diferenciar maiúsculas, entre as equipes não excluídas. O EF não modela
            // índice por expressão, então ele fica só aqui (PontuaContext.TEAMS_COMPANY_NAME_INDEX).
            migrationBuilder.Sql(TEAMS_COMPANY_NAME_INDEX_UP_SQL);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_team_invitation",
                table: "invitations");

            migrationBuilder.Sql(TEAMS_COMPANY_NAME_INDEX_DOWN_SQL);

            migrationBuilder.DropTable(
                name: "team_managers");

            migrationBuilder.DropTable(
                name: "team_members");

            migrationBuilder.DropTable(
                name: "teams");

            migrationBuilder.DropCheckConstraint(
                name: "schedules_records_punches_ck",
                table: "schedules");

            migrationBuilder.DropCheckConstraint(
                name: "schedules_weekly_minutes_ck",
                table: "schedules");

            migrationBuilder.DropIndex(
                name: "ix_invitations_team_id",
                table: "invitations");

            migrationBuilder.DropColumn(
                name: "records_punches",
                table: "schedules");

            migrationBuilder.DropColumn(
                name: "team_id",
                table: "invitations");

            migrationBuilder.DropColumn(
                name: "teams_migration_notice",
                table: "companies");

            migrationBuilder.AddColumn<bool>(
                name: "is_manager",
                table: "members",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "manager_positions",
                columns: table => new
                {
                    manager_position_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')"),
                    member_id = table.Column<long>(type: "bigint", nullable: false),
                    position_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("manager_positions_pkey", x => x.manager_position_id);
                    table.ForeignKey(
                        name: "fk_member_manager_position",
                        column: x => x.member_id,
                        principalTable: "members",
                        principalColumn: "member_id");
                    table.ForeignKey(
                        name: "fk_position_manager_position",
                        column: x => x.position_id,
                        principalTable: "positions",
                        principalColumn: "position_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_manager_positions_member_position",
                table: "manager_positions",
                columns: new[] { "member_id", "position_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_manager_positions_position_id",
                table: "manager_positions",
                column: "position_id");
        }
    }
}

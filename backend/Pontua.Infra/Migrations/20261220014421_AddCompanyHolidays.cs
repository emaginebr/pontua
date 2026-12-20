using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Pontua.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyHolidays : Migration
    {
        // Nome da região único por empresa sem diferenciar maiúsculas (o EF não modela índice por expressão).
        private const string REGIONS_COMPANY_NAME_INDEX_UP_SQL =
            "CREATE UNIQUE INDEX ix_regions_company_name ON regions (company_id, lower(name));";

        private const string REGIONS_COMPANY_NAME_INDEX_DOWN_SQL = "DROP INDEX IF EXISTS ix_regions_company_name;";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "region_id",
                table: "teams",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "regions",
                columns: table => new
                {
                    region_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')"),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "(now() at time zone 'utc')")
                },
                constraints: table =>
                {
                    table.PrimaryKey("regions_pkey", x => x.region_id);
                    table.ForeignKey(
                        name: "fk_company_region",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "company_id");
                });

            migrationBuilder.CreateTable(
                name: "holidays",
                columns: table => new
                {
                    holiday_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    scope = table.Column<int>(type: "integer", nullable: false),
                    region_id = table.Column<long>(type: "bigint", nullable: true),
                    team_id = table.Column<long>(type: "bigint", nullable: true),
                    national_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    created_by_member_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("holidays_pkey", x => x.holiday_id);
                    table.CheckConstraint("ck_holidays_scope", "(scope = 1 AND region_id IS NULL AND team_id IS NULL) OR (scope = 2 AND region_id IS NOT NULL AND team_id IS NULL) OR (scope = 3 AND region_id IS NULL AND team_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_company_holiday",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "company_id");
                    table.ForeignKey(
                        name: "fk_member_holiday_created",
                        column: x => x.created_by_member_id,
                        principalTable: "members",
                        principalColumn: "member_id");
                    table.ForeignKey(
                        name: "fk_region_holiday",
                        column: x => x.region_id,
                        principalTable: "regions",
                        principalColumn: "region_id");
                    table.ForeignKey(
                        name: "fk_team_holiday",
                        column: x => x.team_id,
                        principalTable: "teams",
                        principalColumn: "team_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_teams_region_id",
                table: "teams",
                column: "region_id");

            migrationBuilder.CreateIndex(
                name: "ix_holidays_company_date",
                table: "holidays",
                columns: new[] { "company_id", "date" },
                unique: true,
                filter: "scope = 1");

            migrationBuilder.CreateIndex(
                name: "ix_holidays_created_by_member_id",
                table: "holidays",
                column: "created_by_member_id");

            migrationBuilder.CreateIndex(
                name: "ix_holidays_region_date",
                table: "holidays",
                columns: new[] { "company_id", "date", "region_id" },
                unique: true,
                filter: "scope = 2");

            migrationBuilder.CreateIndex(
                name: "ix_holidays_region_id",
                table: "holidays",
                column: "region_id");

            migrationBuilder.CreateIndex(
                name: "ix_holidays_team_date",
                table: "holidays",
                columns: new[] { "company_id", "date", "team_id" },
                unique: true,
                filter: "scope = 3");

            migrationBuilder.CreateIndex(
                name: "ix_holidays_team_id",
                table: "holidays",
                column: "team_id");

            migrationBuilder.CreateIndex(
                name: "ix_regions_company_id",
                table: "regions",
                column: "company_id");

            migrationBuilder.Sql(REGIONS_COMPANY_NAME_INDEX_UP_SQL);

            migrationBuilder.AddForeignKey(
                name: "fk_region_team",
                table: "teams",
                column: "region_id",
                principalTable: "regions",
                principalColumn: "region_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_region_team",
                table: "teams");

            migrationBuilder.DropTable(
                name: "holidays");

            migrationBuilder.Sql(REGIONS_COMPANY_NAME_INDEX_DOWN_SQL);

            migrationBuilder.DropTable(
                name: "regions");

            migrationBuilder.DropIndex(
                name: "ix_teams_region_id",
                table: "teams");

            migrationBuilder.DropColumn(
                name: "region_id",
                table: "teams");
        }
    }
}

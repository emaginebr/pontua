using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Pontua.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddDayJustifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "day_justifications",
                columns: table => new
                {
                    day_justification_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    member_id = table.Column<long>(type: "bigint", nullable: false),
                    work_date = table.Column<DateOnly>(type: "date", nullable: false),
                    type = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_by_member_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    reviewed_by_member_id = table.Column<long>(type: "bigint", nullable: true),
                    reviewed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    review_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("day_justifications_pkey", x => x.day_justification_id);
                    table.ForeignKey(
                        name: "fk_company_day_justification",
                        column: x => x.company_id,
                        principalTable: "companies",
                        principalColumn: "company_id");
                    table.ForeignKey(
                        name: "fk_member_day_justification",
                        column: x => x.member_id,
                        principalTable: "members",
                        principalColumn: "member_id");
                    table.ForeignKey(
                        name: "fk_member_day_justification_created",
                        column: x => x.created_by_member_id,
                        principalTable: "members",
                        principalColumn: "member_id");
                    table.ForeignKey(
                        name: "fk_member_day_justification_reviewed",
                        column: x => x.reviewed_by_member_id,
                        principalTable: "members",
                        principalColumn: "member_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_day_justifications_company_work_date",
                table: "day_justifications",
                columns: new[] { "company_id", "work_date" });

            migrationBuilder.CreateIndex(
                name: "ix_day_justifications_created_by_member_id",
                table: "day_justifications",
                column: "created_by_member_id");

            migrationBuilder.CreateIndex(
                name: "ix_day_justifications_member_active",
                table: "day_justifications",
                columns: new[] { "member_id", "work_date" },
                unique: true,
                filter: "status IN (1, 2)");

            migrationBuilder.CreateIndex(
                name: "ix_day_justifications_reviewed_by_member_id",
                table: "day_justifications",
                column: "reviewed_by_member_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "day_justifications");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pontua.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddPartialJustification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "end_time",
                table: "day_justifications",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "start_time",
                table: "day_justifications",
                type: "time",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_day_justifications_partial_range",
                table: "day_justifications",
                sql: "(start_time IS NULL) = (end_time IS NULL) AND (start_time IS NULL OR end_time > start_time)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_day_justifications_partial_range",
                table: "day_justifications");

            migrationBuilder.DropColumn(
                name: "end_time",
                table: "day_justifications");

            migrationBuilder.DropColumn(
                name: "start_time",
                table: "day_justifications");
        }
    }
}

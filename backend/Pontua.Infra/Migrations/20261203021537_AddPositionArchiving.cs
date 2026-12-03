using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pontua.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddPositionArchiving : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "archived_at",
                table: "positions",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "archived_by_user_id",
                table: "positions",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_positions_archived_by_user_id",
                table: "positions",
                column: "archived_by_user_id",
                filter: "archived_by_user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_positions_company_active",
                table: "positions",
                column: "company_id",
                filter: "archived_at IS NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_user_position_archived",
                table: "positions",
                column: "archived_by_user_id",
                principalTable: "users",
                principalColumn: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_user_position_archived",
                table: "positions");

            migrationBuilder.DropIndex(
                name: "ix_positions_archived_by_user_id",
                table: "positions");

            migrationBuilder.DropIndex(
                name: "ix_positions_company_active",
                table: "positions");

            migrationBuilder.DropColumn(
                name: "archived_at",
                table: "positions");

            migrationBuilder.DropColumn(
                name: "archived_by_user_id",
                table: "positions");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Domain.Migrations
{
    /// <inheritdoc />
    public partial class AddSmartPlugState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsOn",
                table: "SmartPlugs",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastStateUpdateUtc",
                table: "SmartPlugs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SmartPlugs_StateTopic",
                table: "SmartPlugs",
                column: "StateTopic",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SmartPlugs_StateTopic",
                table: "SmartPlugs");

            migrationBuilder.DropColumn(
                name: "IsOn",
                table: "SmartPlugs");

            migrationBuilder.DropColumn(
                name: "LastStateUpdateUtc",
                table: "SmartPlugs");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FourFiftyMl.Migrations
{
    /// <inheritdoc />
    public partial class AddFarePayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FamilyPaidAt",
                table: "DonorAlerts",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FareDueAt",
                table: "DonorAlerts",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FamilyPaidAt",
                table: "DonorAlerts");

            migrationBuilder.DropColumn(
                name: "FareDueAt",
                table: "DonorAlerts");
        }
    }
}

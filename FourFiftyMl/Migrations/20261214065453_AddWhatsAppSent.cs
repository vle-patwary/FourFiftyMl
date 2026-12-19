using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FourFiftyMl.Migrations
{
    /// <inheritdoc />
    public partial class AddWhatsAppSent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "WhatsAppSentAt",
                table: "DonorAlerts",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WhatsAppSentAt",
                table: "DonorAlerts");
        }
    }
}

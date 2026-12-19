using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FourFiftyMl.Migrations
{
    /// <inheritdoc />
    public partial class AddOfferedTransports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OfferedTransports",
                table: "BloodRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OfferedTransports",
                table: "BloodRequests");
        }
    }
}

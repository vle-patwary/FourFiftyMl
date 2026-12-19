using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FourFiftyMl.Migrations
{
    /// <inheritdoc />
    public partial class AddTravelSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FareAmount",
                table: "DonorAlerts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PickupPoint",
                table: "DonorAlerts",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Transport",
                table: "DonorAlerts",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Travel",
                table: "DonorAlerts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "TravelReceived",
                table: "DonorAlerts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "OffersFare",
                table: "BloodRequests",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "OffersPickup",
                table: "BloodRequests",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "HospitalFares",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HospitalId = table.Column<int>(type: "int", nullable: true),
                    Transport = table.Column<int>(type: "int", nullable: false),
                    OneWay = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HospitalFares", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HospitalFares_Hospitals_HospitalId",
                        column: x => x.HospitalId,
                        principalTable: "Hospitals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HospitalFares_HospitalId",
                table: "HospitalFares",
                column: "HospitalId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HospitalFares");

            migrationBuilder.DropColumn(
                name: "FareAmount",
                table: "DonorAlerts");

            migrationBuilder.DropColumn(
                name: "PickupPoint",
                table: "DonorAlerts");

            migrationBuilder.DropColumn(
                name: "Transport",
                table: "DonorAlerts");

            migrationBuilder.DropColumn(
                name: "Travel",
                table: "DonorAlerts");

            migrationBuilder.DropColumn(
                name: "TravelReceived",
                table: "DonorAlerts");

            migrationBuilder.DropColumn(
                name: "OffersFare",
                table: "BloodRequests");

            migrationBuilder.DropColumn(
                name: "OffersPickup",
                table: "BloodRequests");
        }
    }
}

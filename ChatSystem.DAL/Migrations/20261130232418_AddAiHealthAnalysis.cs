using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChatSystem.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddAiHealthAnalysis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Alerts_PatientId",
                table: "Alerts");

            migrationBuilder.AddColumn<string>(
                name: "DetailsJson",
                table: "Alerts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InputHash",
                table: "Alerts",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ModelName",
                table: "Alerts",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReadingsAnalyzed",
                table: "Alerts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "RequestedByUserId",
                table: "Alerts",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "Alerts",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_PatientId_CreatedAt",
                table: "Alerts",
                columns: new[] { "PatientId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Alerts_PatientId_CreatedAt",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "DetailsJson",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "InputHash",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "ModelName",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "ReadingsAnalyzed",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "RequestedByUserId",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "Alerts");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_PatientId",
                table: "Alerts",
                column: "PatientId");
        }
    }
}

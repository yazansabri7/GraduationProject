using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChatSystem.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddDoctorPatientUnlink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "DoctorPatients",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UnlinkedAt",
                table: "DoctorPatients",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnlinkedByUserId",
                table: "DoctorPatients",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            // Existing links are active, and the counter (which never decreased) is recalculated from the active links
            migrationBuilder.Sql("UPDATE DoctorPatients SET IsActive = 1");
            migrationBuilder.Sql(
                "UPDATE Doctors SET ActivePatientsCount = " +
                "(SELECT COUNT(*) FROM DoctorPatients dp WHERE dp.DoctorId = Doctors.Id AND dp.IsActive = 1)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "DoctorPatients");

            migrationBuilder.DropColumn(
                name: "UnlinkedAt",
                table: "DoctorPatients");

            migrationBuilder.DropColumn(
                name: "UnlinkedByUserId",
                table: "DoctorPatients");
        }
    }
}

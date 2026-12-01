using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChatSystem.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddConfirmationEmailThrottle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ConfirmationEmailLastSentAt",
                table: "Users",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ConfirmationEmailLastSentAt",
                table: "Users");
        }
    }
}

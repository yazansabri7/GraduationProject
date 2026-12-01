using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChatSystem.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddResetPasswordAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ResetPasswordAttempts",
                table: "Users",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ResetPasswordAttempts",
                table: "Users");
        }
    }
}

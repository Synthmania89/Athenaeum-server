using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AthenaeumServer.Data.Migrations
{
    /// <inheritdoc />
    public partial class AdultInBanner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AdultInBanner",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AdultInBanner",
                table: "Users");
        }
    }
}

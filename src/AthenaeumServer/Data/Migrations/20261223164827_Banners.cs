using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AthenaeumServer.Data.Migrations
{
    /// <inheritdoc />
    public partial class Banners : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "BackdropCheckedAt",
                table: "Series",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BackdropSource",
                table: "Series",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BackdropCheckedAt",
                table: "Series");

            migrationBuilder.DropColumn(
                name: "BackdropSource",
                table: "Series");
        }
    }
}

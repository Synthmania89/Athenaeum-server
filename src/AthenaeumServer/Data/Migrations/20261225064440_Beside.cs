using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AthenaeumServer.Data.Migrations
{
    /// <inheritdoc />
    public partial class Beside : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Site",
                table: "PodcastFeeds",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Image",
                table: "PodcastEpisodes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ImageCheckedAt",
                table: "PodcastEpisodes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageFrom",
                table: "PodcastEpisodes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Page",
                table: "PodcastEpisodes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BesideError",
                table: "Libraries",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "KeepBeside",
                table: "Libraries",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "BesideNotes",
                columns: table => new
                {
                    Owner = table.Column<string>(type: "TEXT", nullable: false),
                    Digest = table.Column<string>(type: "TEXT", nullable: false),
                    Files = table.Column<string>(type: "TEXT", nullable: false),
                    At = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BesideNotes", x => x.Owner);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BesideNotes");

            migrationBuilder.DropColumn(
                name: "Site",
                table: "PodcastFeeds");

            migrationBuilder.DropColumn(
                name: "Image",
                table: "PodcastEpisodes");

            migrationBuilder.DropColumn(
                name: "ImageCheckedAt",
                table: "PodcastEpisodes");

            migrationBuilder.DropColumn(
                name: "ImageFrom",
                table: "PodcastEpisodes");

            migrationBuilder.DropColumn(
                name: "Page",
                table: "PodcastEpisodes");

            migrationBuilder.DropColumn(
                name: "BesideError",
                table: "Libraries");

            migrationBuilder.DropColumn(
                name: "KeepBeside",
                table: "Libraries");
        }
    }
}

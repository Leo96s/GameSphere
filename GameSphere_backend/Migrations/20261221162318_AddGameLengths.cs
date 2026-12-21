using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddGameLengths : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AddOns",
                table: "CatalogGames",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<int>(
                name: "CompleteMinutes",
                table: "CatalogGames",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsEndless",
                table: "CatalogGames",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "LengthReadAt",
                table: "CatalogGames",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NormalMinutes",
                table: "CatalogGames",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StoryMinutes",
                table: "CatalogGames",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AddOns",
                table: "CatalogGames");

            migrationBuilder.DropColumn(
                name: "CompleteMinutes",
                table: "CatalogGames");

            migrationBuilder.DropColumn(
                name: "IsEndless",
                table: "CatalogGames");

            migrationBuilder.DropColumn(
                name: "LengthReadAt",
                table: "CatalogGames");

            migrationBuilder.DropColumn(
                name: "NormalMinutes",
                table: "CatalogGames");

            migrationBuilder.DropColumn(
                name: "StoryMinutes",
                table: "CatalogGames");
        }
    }
}

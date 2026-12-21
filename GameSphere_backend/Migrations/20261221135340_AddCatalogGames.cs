using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogGames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CatalogGameId",
                table: "LibraryEntries",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CatalogGames",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    CoverImageId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    RefreshedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogGames", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LibraryEntries_CatalogGameId",
                table: "LibraryEntries",
                column: "CatalogGameId");

            migrationBuilder.CreateIndex(
                name: "IX_CatalogGames_RefreshedAt",
                table: "CatalogGames",
                column: "RefreshedAt");

            migrationBuilder.AddForeignKey(
                name: "FK_LibraryEntries_CatalogGames_CatalogGameId",
                table: "LibraryEntries",
                column: "CatalogGameId",
                principalTable: "CatalogGames",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LibraryEntries_CatalogGames_CatalogGameId",
                table: "LibraryEntries");

            migrationBuilder.DropTable(
                name: "CatalogGames");

            migrationBuilder.DropIndex(
                name: "IX_LibraryEntries_CatalogGameId",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "CatalogGameId",
                table: "LibraryEntries");
        }
    }
}

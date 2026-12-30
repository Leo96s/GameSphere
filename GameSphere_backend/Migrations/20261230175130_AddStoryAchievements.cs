using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddStoryAchievements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FileModifiedAt",
                table: "SaveFiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnreadReason",
                table: "SaveFiles",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ChapterSightings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LibraryEntryId = table.Column<int>(type: "integer", nullable: false),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Chapter = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Previous = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SavedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Totals = table.Column<string>(type: "text", nullable: false),
                    Turn = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChapterSightings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChapterSightings_LibraryEntries_LibraryEntryId",
                        column: x => x.LibraryEntryId,
                        principalTable: "LibraryEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SteamRepeats",
                columns: table => new
                {
                    AppId = table.Column<int>(type: "integer", nullable: false),
                    GameAchievementId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SteamRepeats", x => new { x.AppId, x.GameAchievementId });
                    table.ForeignKey(
                        name: "FK_SteamRepeats_GameAchievements_GameAchievementId",
                        column: x => x.GameAchievementId,
                        principalTable: "GameAchievements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UnreadSeen",
                columns: table => new
                {
                    Game = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UnreadSeen", x => x.Game);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChapterSightings_LibraryEntryId_FileName_Chapter",
                table: "ChapterSightings",
                columns: new[] { "LibraryEntryId", "FileName", "Chapter" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SteamRepeats_GameAchievementId",
                table: "SteamRepeats",
                column: "GameAchievementId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChapterSightings");

            migrationBuilder.DropTable(
                name: "SteamRepeats");

            migrationBuilder.DropTable(
                name: "UnreadSeen");

            migrationBuilder.DropColumn(
                name: "FileModifiedAt",
                table: "SaveFiles");

            migrationBuilder.DropColumn(
                name: "UnreadReason",
                table: "SaveFiles");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddSteamAchievements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "SteamAchievementsDueAt",
                table: "LibraryEntries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SteamAchievements",
                columns: table => new
                {
                    GameAchievementId = table.Column<int>(type: "integer", nullable: false),
                    AppId = table.Column<int>(type: "integer", nullable: false),
                    ApiName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    NamePt = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    DescriptionPt = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    DescriptionEn = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    Icon = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    IconGray = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    IsHidden = table.Column<bool>(type: "boolean", nullable: false),
                    Percent = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SteamAchievements", x => x.GameAchievementId);
                    table.ForeignKey(
                        name: "FK_SteamAchievements_GameAchievements_GameAchievementId",
                        column: x => x.GameAchievementId,
                        principalTable: "GameAchievements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SteamGames",
                columns: table => new
                {
                    AppId = table.Column<int>(type: "integer", nullable: false),
                    AchievementsReadAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SteamGames", x => x.AppId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SteamAchievements_AppId_ApiName",
                table: "SteamAchievements",
                columns: new[] { "AppId", "ApiName" },
                unique: true);

            // Games already linked are read after the deploy, so the earned ones enter by themselves.
            migrationBuilder.Sql("""UPDATE "LibraryEntries" SET "SteamAchievementsDueAt" = now() WHERE "SteamAppId" IS NOT NULL;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The earned ones leave with them, so no XP stays from a set that nothing describes.
            migrationBuilder.Sql("""DELETE FROM "GameAchievements" WHERE "Metric" = 'steam' AND "GameKey" LIKE 'steam:%';""");

            migrationBuilder.DropTable(
                name: "SteamAchievements");

            migrationBuilder.DropTable(
                name: "SteamGames");

            migrationBuilder.DropColumn(
                name: "SteamAchievementsDueAt",
                table: "LibraryEntries");
        }
    }
}

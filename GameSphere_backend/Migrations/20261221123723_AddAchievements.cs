using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddAchievements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GameKey",
                table: "LibraryEntries",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GameAchievements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    GameKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Metric = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Tier = table.Column<int>(type: "integer", nullable: false),
                    Target = table.Column<long>(type: "bigint", nullable: false),
                    Difficulty = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameAchievements", x => x.Id);
                    table.CheckConstraint("CK_GameAchievements_Target", "\"Target\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "EarnedAchievements",
                columns: table => new
                {
                    LibraryEntryId = table.Column<int>(type: "integer", nullable: false),
                    GameAchievementId = table.Column<int>(type: "integer", nullable: false),
                    EarnedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EarnedAchievements", x => new { x.LibraryEntryId, x.GameAchievementId });
                    table.ForeignKey(
                        name: "FK_EarnedAchievements_GameAchievements_GameAchievementId",
                        column: x => x.GameAchievementId,
                        principalTable: "GameAchievements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EarnedAchievements_LibraryEntries_LibraryEntryId",
                        column: x => x.LibraryEntryId,
                        principalTable: "LibraryEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EarnedAchievements_GameAchievementId",
                table: "EarnedAchievements",
                column: "GameAchievementId");

            migrationBuilder.CreateIndex(
                name: "IX_GameAchievements_GameKey_Metric_Tier",
                table: "GameAchievements",
                columns: new[] { "GameKey", "Metric", "Tier" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EarnedAchievements");

            migrationBuilder.DropTable(
                name: "GameAchievements");

            migrationBuilder.DropColumn(
                name: "GameKey",
                table: "LibraryEntries");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddAchievementDifficulties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The sets are shared and fixed, so those stored as epic are raised once. Nothing else moves and nothing goes down.
            migrationBuilder.Sql(
                """
                UPDATE "GameAchievements" goal SET "Difficulty" = CASE WHEN steam."Percent" < 0.5 THEN 'Unique' ELSE 'Legendary' END
                FROM "SteamAchievements" steam
                WHERE steam."GameAchievementId" = goal."Id" AND goal."Difficulty" = 'Epic' AND steam."Percent" < 2;
                """);
            migrationBuilder.Sql(
                """
                UPDATE "GameAchievements" SET "Difficulty" = CASE "Target" WHEN 2000 THEN 'Legendary' ELSE 'Unique' END
                WHERE "Metric" = 'hours' AND "Target" IN (2000, 5000) AND "Difficulty" = 'Epic';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The old code does not know the new names, so it could not read these rows. The goals of a save are new with
            // them, so they are removed, with who earned them (by cascade). The next start of the new version gives them
            // again from the stored saves. Those of Steam and of hours existed as epic, so they go back to it.
            migrationBuilder.Sql(
                """
                DELETE FROM "GameAchievements" WHERE "Difficulty" IN ('Legendary', 'Unique') AND "Metric" NOT IN ('steam', 'hours');
                """);
            migrationBuilder.Sql("""UPDATE "GameAchievements" SET "Difficulty" = 'Epic' WHERE "Difficulty" IN ('Legendary', 'Unique');""");
        }
    }
}

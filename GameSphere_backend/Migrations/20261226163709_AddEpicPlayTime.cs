using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddEpicPlayTime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "FollowsEpic",
                table: "PlayTimeRecords",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The previous version cannot read the Epic source, so a game goes back to another source that it has.
            migrationBuilder.Sql("""
                UPDATE "LibraryEntries" AS entry SET "SelectedPlayTimeSource" = (
                    SELECT record."Source" FROM "PlayTimeRecords" AS record
                    WHERE record."LibraryEntryId" = entry."Id" AND record."Source" <> 'Epic'
                    ORDER BY CASE record."Source" WHEN 'Pc' THEN 1 WHEN 'Steam' THEN 2 WHEN 'Manual' THEN 3 ELSE 4 END
                    LIMIT 1)
                WHERE entry."SelectedPlayTimeSource" = 'Epic';
                DELETE FROM "PlayTimeRecords" WHERE "Source" = 'Epic';
                """);

            migrationBuilder.DropColumn(
                name: "FollowsEpic",
                table: "PlayTimeRecords");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddSteamRecord : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HasSteamRecord",
                table: "LibraryEntries",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsInSteamAccount",
                table: "LibraryEntries",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "FromApp",
                table: "EarnedAchievements",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        // Going back loses where each achievement came from: those of the app then count as of Steam. This is accepted,
        // and the database is always copied before an update.
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HasSteamRecord",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "IsInSteamAccount",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "FromApp",
                table: "EarnedAchievements");
        }
    }
}

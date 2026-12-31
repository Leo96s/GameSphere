using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddRocketLeague : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RocketLeagueCareers",
                columns: table => new
                {
                    LibraryEntryId = table.Column<int>(type: "integer", nullable: false),
                    Wins = table.Column<int>(type: "integer", nullable: true),
                    WinsAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Goals = table.Column<int>(type: "integer", nullable: true),
                    GoalsAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Mvps = table.Column<int>(type: "integer", nullable: true),
                    MvpsAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Saves = table.Column<int>(type: "integer", nullable: true),
                    SavesAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Shots = table.Column<int>(type: "integer", nullable: true),
                    ShotsAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Assists = table.Column<int>(type: "integer", nullable: true),
                    AssistsAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RocketLeagueCareers", x => x.LibraryEntryId);
                    table.ForeignKey(
                        name: "FK_RocketLeagueCareers_LibraryEntries_LibraryEntryId",
                        column: x => x.LibraryEntryId,
                        principalTable: "LibraryEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RocketLeagueMatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LibraryEntryId = table.Column<int>(type: "integer", nullable: false),
                    Key = table.Column<Guid>(type: "uuid", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Won = table.Column<bool>(type: "boolean", nullable: false),
                    Overtime = table.Column<bool>(type: "boolean", nullable: false),
                    Left = table.Column<bool>(type: "boolean", nullable: false),
                    Goals = table.Column<int>(type: "integer", nullable: false),
                    Shots = table.Column<int>(type: "integer", nullable: false),
                    Assists = table.Column<int>(type: "integer", nullable: false),
                    Saves = table.Column<int>(type: "integer", nullable: false),
                    Demos = table.Column<int>(type: "integer", nullable: false),
                    Touches = table.Column<int>(type: "integer", nullable: false),
                    Score = table.Column<int>(type: "integer", nullable: false),
                    Playlist = table.Column<int>(type: "integer", nullable: false),
                    Mvp = table.Column<int>(type: "integer", nullable: false),
                    HatTrick = table.Column<int>(type: "integer", nullable: false),
                    EpicSave = table.Column<int>(type: "integer", nullable: false),
                    Savior = table.Column<int>(type: "integer", nullable: false),
                    AerialGoal = table.Column<int>(type: "integer", nullable: false),
                    BicycleHit = table.Column<int>(type: "integer", nullable: false),
                    OvertimeGoal = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RocketLeagueMatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RocketLeagueMatches_LibraryEntries_LibraryEntryId",
                        column: x => x.LibraryEntryId,
                        principalTable: "LibraryEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RocketLeagueMatches_LibraryEntryId_Key",
                table: "RocketLeagueMatches",
                columns: new[] { "LibraryEntryId", "Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RocketLeagueCareers");

            migrationBuilder.DropTable(
                name: "RocketLeagueMatches");
        }
    }
}

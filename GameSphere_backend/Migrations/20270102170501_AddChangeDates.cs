using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddChangeDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ColorChangedAt",
                table: "LibraryEntries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "HoursChangedAt",
                table: "LibraryEntries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewChangedAt",
                table: "LibraryEntries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StatusChangedAt",
                table: "LibraryEntries",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ColorChangedAt",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "HoursChangedAt",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "ReviewChangedAt",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "StatusChangedAt",
                table: "LibraryEntries");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewsAndCovers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CoverContentType",
                table: "LibraryEntries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CoverKey",
                table: "LibraryEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CoverSizeBytes",
                table: "LibraryEntries",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReviewScore",
                table: "LibraryEntries",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewText",
                table: "LibraryEntries",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAt",
                table: "LibraryEntries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_LibraryEntries_ReviewScore",
                table: "LibraryEntries",
                sql: "\"ReviewScore\" >= 0 AND \"ReviewScore\" <= 10");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_LibraryEntries_ReviewScore",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "CoverContentType",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "CoverKey",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "CoverSizeBytes",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "ReviewScore",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "ReviewText",
                table: "LibraryEntries");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "LibraryEntries");
        }
    }
}

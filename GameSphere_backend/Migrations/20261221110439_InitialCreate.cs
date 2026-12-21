using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UID = table.Column<string>(type: "text", nullable: true),
                    HashedPassword = table.Column<string>(type: "text", nullable: false),
                    FirstName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    LastName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Email = table.Column<string>(type: "text", nullable: false),
                    RegistrationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Gender = table.Column<int>(type: "integer", nullable: false),
                    Image = table.Column<string>(type: "text", nullable: true),
                    Level = table.Column<int>(type: "integer", nullable: false),
                    TotalPoints = table.Column<long>(type: "bigint", nullable: false),
                    isActive = table.Column<bool>(type: "boolean", nullable: false),
                    Role = table.Column<int>(type: "integer", nullable: false),
                    AuthVersion = table.Column<int>(type: "integer", nullable: false),
                    Token = table.Column<string>(type: "text", nullable: true),
                    TokenExpDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResetCodeHash = table.Column<string>(type: "text", nullable: true),
                    ResetCodeAttempts = table.Column<int>(type: "integer", nullable: false),
                    ResetCodeExpiration = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    HasLocalPassword = table.Column<bool>(type: "boolean", nullable: false),
                    PendingEmail = table.Column<string>(type: "text", nullable: true),
                    PendingEmailCodeHash = table.Column<string>(type: "text", nullable: true),
                    PendingEmailCodeAttempts = table.Column<int>(type: "integer", nullable: false),
                    PendingEmailCodeExpiration = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeactivatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IsAnonymized = table.Column<bool>(type: "boolean", nullable: false),
                    RecoveryCodeHash = table.Column<string>(type: "text", nullable: true),
                    RecoveryCodeAttempts = table.Column<int>(type: "integer", nullable: false),
                    RecoveryCodeExpiration = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Users");
        }
    }
}

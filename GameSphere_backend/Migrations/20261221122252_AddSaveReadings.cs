using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameSphere_backend.Migrations
{
    /// <inheritdoc />
    public partial class AddSaveReadings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReadRevision",
                table: "SaveFiles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ReaderId",
                table: "SaveFiles",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SaveMetrics",
                columns: table => new
                {
                    SaveFileId = table.Column<int>(type: "integer", nullable: false),
                    Key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaveMetrics", x => new { x.SaveFileId, x.Key });
                    table.ForeignKey(
                        name: "FK_SaveMetrics_SaveFiles_SaveFileId",
                        column: x => x.SaveFileId,
                        principalTable: "SaveFiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SaveFiles_ReadRevision",
                table: "SaveFiles",
                column: "ReadRevision");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SaveMetrics");

            migrationBuilder.DropIndex(
                name: "IX_SaveFiles_ReadRevision",
                table: "SaveFiles");

            migrationBuilder.DropColumn(
                name: "ReadRevision",
                table: "SaveFiles");

            migrationBuilder.DropColumn(
                name: "ReaderId",
                table: "SaveFiles");
        }
    }
}

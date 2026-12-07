using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiInterview.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPracticeRound : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PracticeRoundId",
                table: "PracticeAttempts",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PracticeRounds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticeRounds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PracticeRounds_Sessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "Sessions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAttempts_PracticeRoundId",
                table: "PracticeAttempts",
                column: "PracticeRoundId");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeRounds_SessionId_CreatedAt",
                table: "PracticeRounds",
                columns: new[] { "SessionId", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_PracticeAttempts_PracticeRounds_PracticeRoundId",
                table: "PracticeAttempts",
                column: "PracticeRoundId",
                principalTable: "PracticeRounds",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PracticeAttempts_PracticeRounds_PracticeRoundId",
                table: "PracticeAttempts");

            migrationBuilder.DropTable(
                name: "PracticeRounds");

            migrationBuilder.DropIndex(
                name: "IX_PracticeAttempts_PracticeRoundId",
                table: "PracticeAttempts");

            migrationBuilder.DropColumn(
                name: "PracticeRoundId",
                table: "PracticeAttempts");
        }
    }
}

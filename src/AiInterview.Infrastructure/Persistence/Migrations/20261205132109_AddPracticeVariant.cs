using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiInterview.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPracticeVariant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "VariantQuestion",
                table: "WeakQuestions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VariantQuestion",
                table: "PracticeAttempts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_WeakQuestions_VariantQuestion_Length",
                table: "WeakQuestions",
                sql: "[VariantQuestion] IS NULL OR DATALENGTH([VariantQuestion]) <= 10000");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PracticeAttempts_VariantQuestion_Length",
                table: "PracticeAttempts",
                sql: "[VariantQuestion] IS NULL OR DATALENGTH([VariantQuestion]) <= 10000");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WeakQuestions_VariantQuestion_Length",
                table: "WeakQuestions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PracticeAttempts_VariantQuestion_Length",
                table: "PracticeAttempts");

            migrationBuilder.DropColumn(
                name: "VariantQuestion",
                table: "WeakQuestions");

            migrationBuilder.DropColumn(
                name: "VariantQuestion",
                table: "PracticeAttempts");
        }
    }
}

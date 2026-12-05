using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiInterview.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWeakPracticeCvAndClassBank : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CvEvidence",
                table: "Turns",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UsesCvItems",
                table: "Sessions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "ClassId",
                table: "Questions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SuggestedAnswer",
                table: "Questions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AiConsentAt",
                table: "AspNetUsers",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiConsentProvider",
                table: "AspNetUsers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WeakQuestions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StudentId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    SourceTurnId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    QuestionBankId = table.Column<int>(type: "int", nullable: true),
                    PositionId = table.Column<int>(type: "int", nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    Language = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    RubricVersionId = table.Column<int>(type: "int", nullable: false),
                    Question = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SkillTags = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    IsCoding = table.Column<bool>(type: "bit", nullable: false),
                    CodeLanguage = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    FirstScore = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    LastScore = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    MasteredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DraftAnswer = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    BusyUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeakQuestions", x => x.Id);
                    table.CheckConstraint("CK_WeakQuestion_AttemptCount", "[AttemptCount] >= 0");
                    table.CheckConstraint("CK_WeakQuestion_Scores", "([FirstScore] IS NULL OR [FirstScore] BETWEEN 0 AND 10) AND ([LastScore] IS NULL OR [LastScore] BETWEEN 0 AND 10)");
                    table.CheckConstraint("CK_WeakQuestion_Source", "([SourceTurnId] IS NOT NULL AND [QuestionBankId] IS NULL) OR ([SourceTurnId] IS NULL AND [QuestionBankId] IS NOT NULL)");
                    table.CheckConstraint("CK_WeakQuestions_DraftAnswer_Length", "[DraftAnswer] IS NULL OR DATALENGTH([DraftAnswer]) <= 40000");
                    table.CheckConstraint("CK_WeakQuestions_Question_Length", "[Question] IS NULL OR DATALENGTH([Question]) <= 10000");
                    table.ForeignKey(
                        name: "FK_WeakQuestions_AspNetUsers_StudentId",
                        column: x => x.StudentId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WeakQuestions_Positions_PositionId",
                        column: x => x.PositionId,
                        principalTable: "Positions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WeakQuestions_Questions_QuestionBankId",
                        column: x => x.QuestionBankId,
                        principalTable: "Questions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WeakQuestions_RubricVersions_RubricVersionId",
                        column: x => x.RubricVersionId,
                        principalTable: "RubricVersions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WeakQuestions_Turns_SourceTurnId",
                        column: x => x.SourceTurnId,
                        principalTable: "Turns",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PracticeAttempts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WeakQuestionId = table.Column<int>(type: "int", nullable: false),
                    AttemptNumber = table.Column<int>(type: "int", nullable: false),
                    Answer = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OverallScore = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    ResultJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Model = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticeAttempts", x => x.Id);
                    table.CheckConstraint("CK_PracticeAttempt_Number", "[AttemptNumber] > 0");
                    table.CheckConstraint("CK_PracticeAttempt_Score", "[OverallScore] BETWEEN 0 AND 10");
                    table.CheckConstraint("CK_PracticeAttempts_Answer_Length", "[Answer] IS NULL OR DATALENGTH([Answer]) <= 40000");
                    table.CheckConstraint("CK_PracticeAttempts_ResultJson_Length", "[ResultJson] IS NULL OR DATALENGTH([ResultJson]) <= 2000000");
                    table.ForeignKey(
                        name: "FK_PracticeAttempts_WeakQuestions_WeakQuestionId",
                        column: x => x.WeakQuestionId,
                        principalTable: "WeakQuestions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Questions_ClassId",
                table: "Questions",
                column: "ClassId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Questions_SuggestedAnswer_Length",
                table: "Questions",
                sql: "[SuggestedAnswer] IS NULL OR DATALENGTH([SuggestedAnswer]) <= 10000");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAttempts_WeakQuestionId_AttemptNumber",
                table: "PracticeAttempts",
                columns: new[] { "WeakQuestionId", "AttemptNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WeakQuestions_PositionId",
                table: "WeakQuestions",
                column: "PositionId");

            migrationBuilder.CreateIndex(
                name: "IX_WeakQuestions_QuestionBankId",
                table: "WeakQuestions",
                column: "QuestionBankId");

            migrationBuilder.CreateIndex(
                name: "IX_WeakQuestions_RubricVersionId",
                table: "WeakQuestions",
                column: "RubricVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_WeakQuestions_SourceTurnId",
                table: "WeakQuestions",
                column: "SourceTurnId",
                unique: true,
                filter: "[SourceTurnId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WeakQuestions_StudentId_QuestionBankId",
                table: "WeakQuestions",
                columns: new[] { "StudentId", "QuestionBankId" },
                unique: true,
                filter: "[QuestionBankId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WeakQuestions_StudentId_Status",
                table: "WeakQuestions",
                columns: new[] { "StudentId", "Status" });

            migrationBuilder.AddForeignKey(
                name: "FK_Questions_Classes_ClassId",
                table: "Questions",
                column: "ClassId",
                principalTable: "Classes",
                principalColumn: "Id");

            migrationBuilder.Sql("""
                INSERT INTO [WeakQuestions] ([StudentId], [SourceTurnId], [PositionId], [Level], [Language], [Kind], [RubricVersionId],
                    [Question], [SkillTags], [IsCoding], [CodeLanguage], [FirstScore], [AttemptCount], [Status], [CreatedAt])
                SELECT s.[StudentId], t.[Id], s.[PositionId], s.[Level], s.[Language], s.[Kind], s.[RubricVersionId],
                    LEFT(t.[Question] COLLATE Latin1_General_100_BIN2, 5000), t.[SkillTags], t.[IsCoding], t.[CodeLanguage], e.[OverallScore], 0, 0, COALESCE(t.[SubmittedAt], t.[CreatedAt])
                FROM [Turns] t
                JOIN [TurnEvaluations] e ON e.[TurnId] = t.[Id]
                JOIN [Sessions] s ON s.[Id] = t.[SessionId]
                WHERE e.[OverallScore] < 5 OR t.[NeedsPractice] = 1;

                UPDATE t SET [NeedsPractice] = 1
                FROM [Turns] t
                JOIN [WeakQuestions] w ON w.[SourceTurnId] = t.[Id]
                WHERE t.[NeedsPractice] = 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Questions_Classes_ClassId",
                table: "Questions");

            migrationBuilder.DropTable(
                name: "PracticeAttempts");

            migrationBuilder.DropTable(
                name: "WeakQuestions");

            migrationBuilder.Sql("""
                DELETE q FROM [QuestionSkillTags] q JOIN [Questions] b ON b.[Id] = q.[QuestionBankId] WHERE b.[ClassId] IS NOT NULL;
                DELETE FROM [Questions] WHERE [ClassId] IS NOT NULL;
                """);

            migrationBuilder.DropIndex(
                name: "IX_Questions_ClassId",
                table: "Questions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Questions_SuggestedAnswer_Length",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "CvEvidence",
                table: "Turns");

            migrationBuilder.DropColumn(
                name: "UsesCvItems",
                table: "Sessions");

            migrationBuilder.DropColumn(
                name: "ClassId",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "SuggestedAnswer",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "AiConsentAt",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "AiConsentProvider",
                table: "AspNetUsers");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrainTrain.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddQuestionReplacedBy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReplacedById",
                table: "Questions",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Questions_ReplacedById",
                table: "Questions",
                column: "ReplacedById");

            migrationBuilder.AddForeignKey(
                name: "FK_Questions_Questions_ReplacedById",
                table: "Questions",
                column: "ReplacedById",
                principalTable: "Questions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Questions_Questions_ReplacedById",
                table: "Questions");

            migrationBuilder.DropIndex(
                name: "IX_Questions_ReplacedById",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "ReplacedById",
                table: "Questions");
        }
    }
}

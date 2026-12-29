using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BrainTrain.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CuentasPortalYLigas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Borrar una cuenta (B1) conserva los duelos de los demás y los recibos de pago
            // anonimizados: el retador y el comprador pasan a admitir NULL (ON DELETE SET NULL).
            // AuthCodes guarda los códigos de recuperar contraseña (A6) y de entrar al portal (B2).
            // El índice nuevo de Users cubre el ranking de una división de liga (B3).
            migrationBuilder.DropForeignKey(
                name: "FK_Duels_Users_ChallengerUserId",
                table: "Duels");

            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseReceipts_Users_UserId",
                table: "PurchaseReceipts");

            migrationBuilder.AlterColumn<long>(
                name: "UserId",
                table: "PurchaseReceipts",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AlterColumn<long>(
                name: "ChallengerUserId",
                table: "Duels",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.CreateTable(
                name: "AuthCodes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Purpose = table.Column<int>(type: "integer", nullable: false),
                    CodeHash = table.Column<string>(type: "character varying(88)", maxLength: 88, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    UsedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuthCodes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AuthCodes_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Users_WeekStartUtc_LeagueTier_WeeklyXp",
                table: "Users",
                columns: new[] { "WeekStartUtc", "LeagueTier", "WeeklyXp" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_AuthCodes_Purpose_CodeHash",
                table: "AuthCodes",
                columns: new[] { "Purpose", "CodeHash" });

            migrationBuilder.CreateIndex(
                name: "IX_AuthCodes_UserId_Purpose",
                table: "AuthCodes",
                columns: new[] { "UserId", "Purpose" });

            migrationBuilder.AddForeignKey(
                name: "FK_Duels_Users_ChallengerUserId",
                table: "Duels",
                column: "ChallengerUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseReceipts_Users_UserId",
                table: "PurchaseReceipts",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Duels_Users_ChallengerUserId",
                table: "Duels");

            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseReceipts_Users_UserId",
                table: "PurchaseReceipts");

            // El esquema anterior no admite filas sin usuario (cuentas borradas): se descartan.
            migrationBuilder.Sql("DELETE FROM \"PurchaseReceipts\" WHERE \"UserId\" IS NULL;");
            migrationBuilder.Sql("DELETE FROM \"Duels\" WHERE \"ChallengerUserId\" IS NULL;");

            migrationBuilder.DropTable(
                name: "AuthCodes");

            migrationBuilder.DropIndex(
                name: "IX_Users_WeekStartUtc_LeagueTier_WeeklyXp",
                table: "Users");

            migrationBuilder.AlterColumn<long>(
                name: "UserId",
                table: "PurchaseReceipts",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.AlterColumn<long>(
                name: "ChallengerUserId",
                table: "Duels",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Duels_Users_ChallengerUserId",
                table: "Duels",
                column: "ChallengerUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseReceipts_Users_UserId",
                table: "PurchaseReceipts",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}

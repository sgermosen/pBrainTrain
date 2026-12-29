using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BrainTrain.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PagosReembolsosYAnuncios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Reembolsos (C3): el recibo guarda cuándo se reembolsó o anuló (RefundedAtUtc) y los días
            // de Premium que otorgó, para retirarlos. AdRewardGrants guarda las recompensas de anuncios
            // que AdMob confirmó por SSV (C5); reward-life consume una pendiente.
            migrationBuilder.AddColumn<int>(
                name: "PremiumDaysGranted",
                table: "PurchaseReceipts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "RefundedAtUtc",
                table: "PurchaseReceipts",
                type: "timestamp with time zone",
                nullable: true);

            // Recibos de membresía de antes de esta migración: los días que otorgaron según el catálogo
            // publicado (mensual 30, anual 365).
            migrationBuilder.Sql(
                "UPDATE \"PurchaseReceipts\" SET \"PremiumDaysGranted\" = 30 WHERE \"ProductId\" = 'braintrain.premium.month';");
            migrationBuilder.Sql(
                "UPDATE \"PurchaseReceipts\" SET \"PremiumDaysGranted\" = 365 WHERE \"ProductId\" = 'braintrain.premium.year';");

            migrationBuilder.CreateTable(
                name: "AdRewardGrants",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TransactionId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ConsumedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdRewardGrants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdRewardGrants_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdRewardGrants_TransactionId",
                table: "AdRewardGrants",
                column: "TransactionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AdRewardGrants_UserId_ConsumedAtUtc_CreatedAtUtc",
                table: "AdRewardGrants",
                columns: new[] { "UserId", "ConsumedAtUtc", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdRewardGrants");

            migrationBuilder.DropColumn(
                name: "PremiumDaysGranted",
                table: "PurchaseReceipts");

            migrationBuilder.DropColumn(
                name: "RefundedAtUtc",
                table: "PurchaseReceipts");
        }
    }
}

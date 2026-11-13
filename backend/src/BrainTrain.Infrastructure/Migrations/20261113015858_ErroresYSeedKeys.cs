using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrainTrain.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ErroresYSeedKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Duels_IsOpenToPublic_Status",
                table: "Duels");

            migrationBuilder.AddColumn<DateTime>(
                name: "PracticePackAtUtc",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SeedKey",
                table: "Questions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OpponentJoinedAtUtc",
                table: "Duels",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Questions_SeedKey",
                table: "Questions",
                column: "SeedKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Duels_IsOpenToPublic_Status_CreatedAtUtc",
                table: "Duels",
                columns: new[] { "IsOpenToPublic", "Status", "CreatedAtUtc" });

            // ----- Datos (SQL estándar: vale en PostgreSQL y en SQLite) -----

            // Una cuenta ascendida a email+contraseña ya no es "del dispositivo": suelta el DeviceId
            // para que "Jugar como invitado" en ese teléfono cree un invitado nuevo (antes devolvía
            // la cuenta registrada sin pedir contraseña).
            migrationBuilder.Sql("UPDATE \"Users\" SET \"DeviceId\" = NULL WHERE \"IsGuest\" = FALSE;");

            // Duelos ya aceptados: la ventana del rival empieza cuando inició su partida del duelo.
            migrationBuilder.Sql(
                "UPDATE \"Duels\" SET \"OpponentJoinedAtUtc\" = (" +
                "SELECT MIN(s.\"StartedAtUtc\") FROM \"GameSessions\" AS s " +
                "WHERE s.\"DuelId\" = \"Duels\".\"Id\" AND s.\"UserId\" = \"Duels\".\"OpponentUserId\") " +
                "WHERE \"OpponentUserId\" IS NOT NULL;");

            // SeedKey de las preguntas existentes: lo rellena SeedService al arrancar (mismo cálculo
            // en C#: hash de texto normalizado; SQL no lo puede reproducir de forma portable).
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Los DeviceId liberados no se restauran (no hace falta: ninguna versión los necesita).
            migrationBuilder.DropIndex(
                name: "IX_Questions_SeedKey",
                table: "Questions");

            migrationBuilder.DropIndex(
                name: "IX_Duels_IsOpenToPublic_Status_CreatedAtUtc",
                table: "Duels");

            migrationBuilder.DropColumn(
                name: "PracticePackAtUtc",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "SeedKey",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "OpponentJoinedAtUtc",
                table: "Duels");

            migrationBuilder.CreateIndex(
                name: "IX_Duels_IsOpenToPublic_Status",
                table: "Duels",
                columns: new[] { "IsOpenToPublic", "Status" });
        }
    }
}

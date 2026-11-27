using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CatalogoAnimes.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class TranslateKitsuSynopses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "NextTranslationAttemptAt",
                table: "Metadata",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SynopsisPtBr",
                table: "Metadata",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TranslationAttempts",
                table: "Metadata",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TranslationOffset",
                table: "Metadata",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_Metadata_NextTranslationAttemptAt",
                table: "Metadata",
                column: "NextTranslationAttemptAt");

            migrationBuilder.Sql("""
                UPDATE Metadata
                SET NextTranslationAttemptAt = CURRENT_TIMESTAMP
                WHERE Provider = 'Kitsu' AND Language IN ('en', 'en-US') AND trim(Synopsis) <> '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Metadata_NextTranslationAttemptAt",
                table: "Metadata");

            migrationBuilder.DropColumn(
                name: "NextTranslationAttemptAt",
                table: "Metadata");

            migrationBuilder.DropColumn(
                name: "SynopsisPtBr",
                table: "Metadata");

            migrationBuilder.DropColumn(
                name: "TranslationAttempts",
                table: "Metadata");

            migrationBuilder.DropColumn(
                name: "TranslationOffset",
                table: "Metadata");
        }
    }
}

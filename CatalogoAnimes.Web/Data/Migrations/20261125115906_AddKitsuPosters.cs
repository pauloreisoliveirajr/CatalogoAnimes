using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CatalogoAnimes.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddKitsuPosters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PosterUrl",
                table: "Metadata",
                type: "TEXT",
                nullable: true);

            migrationBuilder.Sql("""
                INSERT INTO MetadataJobs (AnimeId, Status, Attempts, NextAttemptAt)
                SELECT metadata.AnimeId, 0, 0, CURRENT_TIMESTAMP
                FROM Metadata AS metadata
                WHERE metadata.Provider = 'Kitsu' AND metadata.ExternalId > 0
                  AND EXISTS (SELECT 1 FROM Folders WHERE AnimeId = metadata.AnimeId)
                  AND NOT EXISTS (SELECT 1 FROM MetadataJobs WHERE AnimeId = metadata.AnimeId AND Status <> 2);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PosterUrl",
                table: "Metadata");
        }
    }
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CatalogoAnimes.Web.Data.Migrations;

[DbContext(typeof(CatalogDbContext))]
[Migration("20261124191000_UseKitsuMetadata")]
public sealed class UseKitsuMetadata : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DELETE FROM MetadataCandidates
            WHERE AnimeId IN (SELECT AnimeId FROM Metadata WHERE Provider = 'TMDB');

            DELETE FROM Metadata WHERE Provider = 'TMDB';

            UPDATE MetadataJobs
            SET Status = 0, Attempts = 0, NextAttemptAt = CURRENT_TIMESTAMP, LastError = NULL
            WHERE Status <> 2 AND AnimeId NOT IN (SELECT AnimeId FROM Metadata);

            INSERT INTO MetadataJobs (AnimeId, Status, Attempts, NextAttemptAt)
            SELECT DISTINCT folder.AnimeId, 0, 0, CURRENT_TIMESTAMP
            FROM Folders AS folder
            JOIN Sources AS source ON source.Id = folder.SourceId
            WHERE source.IsDemo = 0
              AND NOT EXISTS (SELECT 1 FROM Metadata WHERE AnimeId = folder.AnimeId)
              AND NOT EXISTS (SELECT 1 FROM MetadataJobs WHERE AnimeId = folder.AnimeId AND Status <> 2);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new NotSupportedException("Restaure um backup anterior à troca do provedor para reverter esta migração.");
    }
}

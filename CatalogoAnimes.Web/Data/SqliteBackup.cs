using Microsoft.Data.Sqlite;

namespace CatalogoAnimes.Web.Data;

public static class SqliteBackup
{
    public static void Create(string sourcePath, string backupPath)
    {
        var destination = Path.GetFullPath(backupPath);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".catalog-{Guid.NewGuid():N}.db");
        try
        {
            using (var source = new SqliteConnection(ConnectionString(sourcePath, SqliteOpenMode.ReadOnly)))
            using (var copy = new SqliteConnection(ConnectionString(temporary, SqliteOpenMode.ReadWriteCreate)))
            {
                source.Open();
                copy.Open();
                source.BackupDatabase(copy);
                using var command = copy.CreateCommand();
                command.CommandText = "PRAGMA integrity_check;";
                if (command.ExecuteScalar() as string != "ok")
                    throw new InvalidDataException("A cópia do catálogo falhou na verificação de integridade.");
            }
            File.Move(temporary, destination);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static string ConnectionString(string path, SqliteOpenMode mode) => new SqliteConnectionStringBuilder
    {
        DataSource = Path.GetFullPath(path),
        Mode = mode,
        Pooling = false
    }.ToString();
}

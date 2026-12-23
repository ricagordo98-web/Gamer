using Microsoft.Data.Sqlite;

namespace Gamer.Api.Features.Backups;

public static class SqliteCopier
{
    public static void Export(string databasePath, string targetPath)
    {
        string temporary = $"{targetPath}.tmp";
        File.Delete(temporary);
        using (SqliteConnection source = Open(databasePath, SqliteOpenMode.ReadWrite))
        using (SqliteConnection target = Open(temporary, SqliteOpenMode.ReadWriteCreate))
        {
            source.BackupDatabase(target);

            // The copy inherits WAL mode from the live database; a standalone file must not depend on side files.
            Execute(target, "PRAGMA journal_mode = DELETE;");
        }

        File.Move(temporary, targetPath);
    }

    public static void Import(string backupPath, string databasePath)
    {
        using SqliteConnection source = Open(backupPath, SqliteOpenMode.ReadOnly);
        using SqliteConnection target = Open(databasePath, SqliteOpenMode.ReadWrite);
        source.BackupDatabase(target);
    }

    public static bool IsHealthy(string path) => Query(path, "PRAGMA integrity_check;") is ["ok"];

    public static IReadOnlyList<string> Migrations(string path) => Query(path, "SELECT MigrationId FROM __EFMigrationsHistory;");

    public static int CountGames(string path) => int.Parse(Query(path, "SELECT COUNT(*) FROM Games;")[0]);

    private static List<string> Query(string path, string sql)
    {
        using SqliteConnection connection = Open(path, SqliteOpenMode.ReadOnly);
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        using SqliteDataReader reader = command.ExecuteReader();
        List<string> rows = [];
        while (reader.Read())
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        SqliteConnection connection = new(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }
}

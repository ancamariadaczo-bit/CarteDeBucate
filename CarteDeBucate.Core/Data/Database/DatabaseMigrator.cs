using Microsoft.Data.Sqlite;

public class DatabaseMigrator
{
    private readonly string _connectionString;

    public DatabaseMigrator(string databasePath)
    {
        _connectionString = SqliteConnectionStringFactory.Create(databasePath);
    }

    public void ApplyMigrations()
    {
        using SqliteConnection connection = new SqliteConnection(_connectionString);
        connection.Open();

        EnsureSchemaMigrationsTableExists(connection);

        foreach (DatabaseMigration migration in GetMigrations())
        {
            if (WasMigrationApplied(connection, migration.Version))
            {
                continue;
            }

            if (IsMigrationAlreadyPresentInSchema(connection, migration))
            {
                SaveMigration(connection, migration);
                continue;
            }

            ApplyMigration(connection, migration);
        }
    }

    public Guid BootstrapLineage()
    {
        using SqliteConnection connection = new SqliteConnection(_connectionString);
        connection.Open();

        using (SqliteCommand durability = connection.CreateCommand())
        {
            durability.CommandText = "PRAGMA synchronous = EXTRA;";
            durability.ExecuteNonQuery();
        }

        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO DatabaseMetadata (Id, LineageUuid)
            VALUES (1, $lineageUuid)
            ON CONFLICT (Id) DO NOTHING;
            """;
        command.Parameters.AddWithValue("$lineageUuid", Guid.NewGuid().ToString("D"));
        command.ExecuteNonQuery();

        Guid lineageUuid = ReadLineage(command);
        transaction.Commit();
        return lineageUuid;
    }

    public Guid ReadLineage()
    {
        SqliteConnectionStringBuilder options = new(_connectionString)
        {
            // The installed database may need SQLite's own journal recovery before a read.
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        };
        using SqliteConnection connection = new(options.ToString());
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        return ReadLineage(command);
    }

    private static Guid ReadLineage(SqliteCommand command)
    {
        command.CommandText = "SELECT Id, LineageUuid FROM DatabaseMetadata;";
        using SqliteDataReader reader = command.ExecuteReader();
        if (!reader.Read() || reader.GetInt64(0) != 1 || reader.GetValue(1) is not string storedUuid ||
            !Guid.TryParseExact(storedUuid, "D", out Guid lineageUuid) ||
            lineageUuid == Guid.Empty || storedUuid != lineageUuid.ToString("D") || reader.Read())
        {
            throw new InvalidDataException("The database lineage UUID is missing or invalid.");
        }

        return lineageUuid;
    }

    private static List<DatabaseMigration> GetMigrations()
    {
        return new List<DatabaseMigration>
        {
            new DatabaseMigration(1, "Add recipe status column", DatabaseScripts.AddRecipeStatusColumn),
            new DatabaseMigration(2, "Create Users table", DatabaseScripts.CreateUsersTable),
            new DatabaseMigration(3, "Add user id to recipes", DatabaseScripts.AddUserIdToRecipes),
            new DatabaseMigration(4, "Create RecipePhotos table", DatabaseScripts.CreateRecipePhotosSchema),
            new DatabaseMigration(6, "Make recipe source URL optional", DatabaseScripts.MakeRecipeSourceUrlOptional),
            new DatabaseMigration(7, "Create user email tokens table", DatabaseScripts.CreateUserEmailTokensSchema),
            new DatabaseMigration(8, "Add user security version column", DatabaseScripts.AddUserSecurityVersionColumn),
            new DatabaseMigration(9, "Allow password reset token purpose", DatabaseScripts.AllowPasswordResetTokenPurpose),
            new DatabaseMigration(10, "Add account identity and database lineage", DatabaseScripts.AddAccountIdentityAndLineage)
        };
    }

    private static void EnsureSchemaMigrationsTableExists(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = DatabaseScripts.CreateSchemaMigrationsTable;
        command.ExecuteNonQuery();
    }

    private static bool WasMigrationApplied(SqliteConnection connection, int version)
    {
        using SqliteCommand command = connection.CreateCommand();

        command.CommandText = """
            SELECT COUNT(*)
            FROM SchemaMigrations
            WHERE Version = @Version;
            """;

        command.Parameters.AddWithValue("@Version", version);

        long count = (long)command.ExecuteScalar()!;

        return count > 0;
    }

    private static bool IsMigrationAlreadyPresentInSchema(SqliteConnection connection, DatabaseMigration migration)
    {
        return migration.Version switch
        {
            1 => ColumnExists(connection, "Recipes", "Status"),
            2 => TableExists(connection, "Users"),
            3 => ColumnExists(connection, "Recipes", "UserId"),
            4 => TableExists(connection, "RecipePhotos"),
            6 => IsColumnNullable(connection, "Recipes", "SourceUrl"),
            7 => HasUserEmailTokenSchema(connection),
            8 => ColumnExists(connection, "Users", "SecurityVersion"),
            9 => TableSqlContains(connection, "UserEmailTokens", "Purpose IN (1, 2, 3)"),
            _ => false
        };
    }

    private static bool TableSqlContains(SqliteConnection connection, string tableName, string text)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT sql
            FROM sqlite_master
            WHERE type = 'table'
            AND name = @TableName;
            """;
        command.Parameters.AddWithValue("@TableName", tableName);

        return command.ExecuteScalar() is string sql &&
            sql.Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasUserEmailTokenSchema(SqliteConnection connection)
    {
        return TableExists(connection, "UserEmailTokens") &&
            ColumnExists(connection, "UserEmailTokens", "UserId") &&
            ColumnExists(connection, "UserEmailTokens", "Purpose") &&
            ColumnExists(connection, "UserEmailTokens", "TokenHash") &&
            ColumnExists(connection, "UserEmailTokens", "TargetEmail") &&
            ColumnExists(connection, "UserEmailTokens", "Culture") &&
            ColumnExists(connection, "UserEmailTokens", "CreatedAtUtc") &&
            ColumnExists(connection, "UserEmailTokens", "ExpiresAtUtc") &&
            ColumnExists(connection, "UserEmailTokens", "UsedAtUtc") &&
            ColumnExists(connection, "UserEmailTokens", "RevokedAtUtc") &&
            IndexExists(connection, "IX_UserEmailTokens_TokenHash") &&
            IndexExists(connection, "IX_UserEmailTokens_ActivePurpose") &&
            IndexExists(connection, "IX_UserEmailTokens_UserPurposeExpiry");
    }

    private static bool IsColumnNullable(SqliteConnection connection, string tableName, string columnName)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({tableName});";
        using SqliteDataReader reader = command.ExecuteReader();

        while (reader.Read())
        {
            if (reader.GetString(reader.GetOrdinal("name"))
                .Equals(columnName, StringComparison.OrdinalIgnoreCase))
            {
                return reader.GetInt32(reader.GetOrdinal("notnull")) == 0;
            }
        }

        return false;
    }

    private static bool ColumnExists(SqliteConnection connection, string tableName, string columnName)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({tableName});";

        using SqliteDataReader reader = command.ExecuteReader();

        while (reader.Read())
        {
            string existingColumnName = reader.GetString(reader.GetOrdinal("name"));

            if (existingColumnName.Equals(columnName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IndexExists(SqliteConnection connection, string indexName)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'index'
            AND name = @IndexName;
            """;
        command.Parameters.AddWithValue("@IndexName", indexName);

        return (long)command.ExecuteScalar()! > 0;
    }

    private static bool TableExists(SqliteConnection connection, string tableName)
    {
        using SqliteCommand command = connection.CreateCommand();

        command.CommandText = """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'table'
            AND name = @TableName;
            """;

        command.Parameters.AddWithValue("@TableName", tableName);

        long count = (long)command.ExecuteScalar()!;

        return count > 0;
    }

    private static void ApplyMigration(SqliteConnection connection, DatabaseMigration migration)
    {
        using SqliteTransaction transaction = connection.BeginTransaction();

        try
        {
            using SqliteCommand migrationCommand = connection.CreateCommand();
            migrationCommand.Transaction = transaction;
            migrationCommand.CommandText = migration.Sql;
            migrationCommand.ExecuteNonQuery();

            SaveMigration(connection, migration, transaction);

            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    private static void SaveMigration(
        SqliteConnection connection,
        DatabaseMigration migration,
        SqliteTransaction? transaction = null)
    {
        using SqliteCommand saveMigrationCommand = connection.CreateCommand();
        saveMigrationCommand.Transaction = transaction;
        saveMigrationCommand.CommandText = """
            INSERT INTO SchemaMigrations (Version, Name, AppliedAt)
            VALUES (@Version, @Name, @AppliedAt);
            """;

        saveMigrationCommand.Parameters.AddWithValue("@Version", migration.Version);
        saveMigrationCommand.Parameters.AddWithValue("@Name", migration.Name);
        saveMigrationCommand.Parameters.AddWithValue("@AppliedAt", DateTime.UtcNow.ToString("O"));

        saveMigrationCommand.ExecuteNonQuery();
    }
}

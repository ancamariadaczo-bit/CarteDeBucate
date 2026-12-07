using Microsoft.Data.Sqlite;

public class DatabaseMigratorTests
{
    [Fact]
    public void ApplyMigrations_WhenStatusColumnAlreadyExists_ShouldRecordMigration()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            DatabaseInitializer initializer = new DatabaseInitializer(databasePath);
            initializer.Initialize();

            DatabaseMigrator migrator = new DatabaseMigrator(databasePath);
            migrator.ApplyMigrations();

            Assert.True(MigrationWasRecorded(databasePath, 1));
            Assert.True(MigrationWasRecorded(databasePath, 2));
            Assert.True(MigrationWasRecorded(databasePath, 3));
            Assert.True(MigrationWasRecorded(databasePath, 7));
            Assert.True(MigrationWasRecorded(databasePath, 8));
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void ApplyMigrations_WhenStatusColumnIsMissing_ShouldAddStatusColumn()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            CreateOldRecipesTable(databasePath);

            DatabaseMigrator migrator = new DatabaseMigrator(databasePath);
            migrator.ApplyMigrations();

            Assert.True(ColumnExists(databasePath, "Recipes", "Status"));
            Assert.True(ColumnExists(databasePath, "Recipes", "UserId"));
            Assert.True(TableExists(databasePath, "Users"));
            Assert.True(ColumnExists(databasePath, "Users", "SecurityVersion"));
            Assert.True(TableExists(databasePath, "UserEmailTokens"));
            Assert.True(MigrationWasRecorded(databasePath, 1));
            Assert.True(MigrationWasRecorded(databasePath, 2));
            Assert.True(MigrationWasRecorded(databasePath, 3));
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void ApplyMigrations_WhenOldDatabaseHasNoRecipePhotos_ShouldCreateTableAndIndex()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            CreateOldRecipesTable(databasePath);

            DatabaseMigrator migrator = new DatabaseMigrator(databasePath);
            migrator.ApplyMigrations();

            Assert.True(TableExists(databasePath, "RecipePhotos"));
            Assert.True(IndexExists(
                databasePath,
                "IX_RecipePhotos_RecipeId_DisplayOrder_Id"));
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void ApplyMigrations_WhenRecipePhotosTableAlreadyExists_ShouldRecordMigration4()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            DatabaseInitializer initializer = new DatabaseInitializer(databasePath);
            initializer.Initialize();

            DatabaseMigrator migrator = new DatabaseMigrator(databasePath);
            migrator.ApplyMigrations();

            Assert.True(MigrationWasRecorded(databasePath, 4));
            Assert.True(MigrationWasRecorded(databasePath, 7));
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void ApplyMigrations_WhenRunTwice_ShouldRecordSchemaMigrationsOnce()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            CreateOldRecipesTable(databasePath);

            DatabaseMigrator migrator = new DatabaseMigrator(databasePath);
            migrator.ApplyMigrations();
            migrator.ApplyMigrations();

            Assert.Equal(1L, MigrationRecordCount(databasePath, 4));
            Assert.Equal(1L, MigrationRecordCount(databasePath, 6));
            Assert.Equal(1L, MigrationRecordCount(databasePath, 7));
            Assert.Equal(1L, MigrationRecordCount(databasePath, 8));
            Assert.Equal(1L, MigrationRecordCount(databasePath, 9));
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void ApplyMigrations_WhenUpgradingAccounts_ShouldKeepIdsAndAssignStableUuids()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            new DatabaseInitializer(databasePath).Initialize();
            int firstId = InsertOldUser(databasePath);
            int secondId = InsertOldUser(databasePath, "maria@example.com");
            DatabaseMigrator migrator = new(databasePath);
            DatabaseUserRepository users = new(databasePath);

            migrator.ApplyMigrations();
            User first = Assert.IsType<User>(users.GetById(firstId));
            User second = Assert.IsType<User>(users.GetById(secondId));
            migrator.ApplyMigrations();

            Assert.True(MigrationWasRecorded(databasePath, 10));
            Assert.NotEqual(Guid.Empty, first.AccountUuid);
            Assert.NotEqual(Guid.Empty, second.AccountUuid);
            Assert.NotEqual(first.AccountUuid, second.AccountUuid);
            Assert.Equal(first.AccountUuid, users.GetById(firstId)?.AccountUuid);
            Assert.Equal(second.AccountUuid, users.GetById(secondId)?.AccountUuid);
            Assert.Empty(ReadForeignKeyCheck(databasePath));
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void BootstrapLineage_WhenRepeated_ShouldPreserveTheOriginalUuid()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            AppServiceFactory.EnsureDatabaseIsUpToDate(databasePath);
            using SqliteConnection connection =
                new(SqliteConnectionStringFactory.Create(databasePath));
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT LineageUuid FROM DatabaseMetadata;";
            Assert.Null(command.ExecuteScalar());

            var migrator = new DatabaseMigrator(databasePath);
            Assert.Throws<InvalidOperationException>(() => migrator.ReadLineageUuid());
            Assert.Null(command.ExecuteScalar());

            Guid lineageUuid = migrator.BootstrapLineage();

            Assert.NotEqual(Guid.Empty, lineageUuid);
            Assert.Equal(lineageUuid, new DatabaseMigrator(databasePath).ReadLineageUuid());
            Assert.Equal(lineageUuid, new DatabaseMigrator(databasePath).BootstrapLineage());
            Assert.Equal(lineageUuid.ToString("D"), command.ExecuteScalar());
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void ApplyMigrations_WhenTokenTableAllowsOnlyTwoPurposes_ShouldRebuildItAndKeepEveryRow()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            CreateOldRecipesTable(databasePath);
            CreateOldUsersTable(databasePath);
            int userId = InsertOldUser(databasePath);
            CreateTokenTableBeforeMigration9(databasePath);
            List<object?[]> tokensBefore = InsertTokensBeforeMigration9(databasePath, userId);

            DatabaseMigrator migrator = new DatabaseMigrator(databasePath);
            migrator.ApplyMigrations();

            Assert.True(MigrationWasRecorded(databasePath, 9));
            Assert.Equal(tokensBefore, ReadTokens(databasePath));
            Assert.True(IndexExists(databasePath, "IX_UserEmailTokens_TokenHash"));
            Assert.True(IndexExists(databasePath, "IX_UserEmailTokens_ActivePurpose"));
            Assert.True(IndexExists(databasePath, "IX_UserEmailTokens_UserPurposeExpiry"));
            Assert.False(TableExists(databasePath, "UserEmailTokens_New"));
            Assert.Empty(ReadForeignKeyCheck(databasePath));

            InsertToken(databasePath, userId, 3, CreateTokenHash(10), usedAtUtc: null);
            Assert.Throws<SqliteException>(() =>
                InsertToken(databasePath, userId, 4, CreateTokenHash(11), usedAtUtc: null));
            Assert.Throws<SqliteException>(() =>
                InsertToken(databasePath, userId, 3, CreateTokenHash(12), usedAtUtc: null));
            Assert.Throws<SqliteException>(() =>
                InsertToken(databasePath, userId, 3, CreateTokenHash(1), usedAtUtc: "2026-11-01T10:00:00.0000000Z"));
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void ApplyMigrations_WhenTokenTableRebuilt_ShouldStillDeleteTokensWithTheirUser()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            CreateOldRecipesTable(databasePath);
            CreateOldUsersTable(databasePath);
            int userId = InsertOldUser(databasePath);
            CreateTokenTableBeforeMigration9(databasePath);
            InsertTokensBeforeMigration9(databasePath, userId);

            new DatabaseMigrator(databasePath).ApplyMigrations();
            DeleteUser(databasePath, userId);

            Assert.Empty(ReadTokens(databasePath));
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void ApplyMigrations_WhenDatabaseIsNew_ShouldRecordMigration9WithoutRebuildingTokens()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            new DatabaseInitializer(databasePath).Initialize();
            string tableSqlBefore = ReadTableSql(databasePath, "UserEmailTokens");

            new DatabaseMigrator(databasePath).ApplyMigrations();

            Assert.True(MigrationWasRecorded(databasePath, 9));
            Assert.Equal(tableSqlBefore, ReadTableSql(databasePath, "UserEmailTokens"));
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void ApplyMigrations_WhenRecipesExist_ShouldPreserveExistingRecipes()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            CreateOldRecipesTable(databasePath);
            int recipeId = InsertOldRecipe(databasePath);

            DatabaseMigrator migrator = new DatabaseMigrator(databasePath);
            migrator.ApplyMigrations();

            AssertOldRecipeWasPreserved(databasePath, recipeId);
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void ApplyMigrations_ShouldMakeSourceUrlNullableAndPreserveForeignKeys()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            CreateOldRecipesTable(databasePath);
            int recipeId = InsertOldRecipe(databasePath);

            DatabaseMigrator migrator = new DatabaseMigrator(databasePath);
            migrator.ApplyMigrations();

            Assert.True(MigrationWasRecorded(databasePath, 6));
            Assert.True(SourceUrlIsNullable(databasePath));
            AssertOldRecipeWasPreserved(databasePath, recipeId);
            Assert.IsType<DBNull>(InsertRecipeWithNullSourceUrl(databasePath));
            Assert.Empty(ReadForeignKeyCheck(databasePath));
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void ApplyMigrations_WhenUsersExistWithoutSecurityVersion_ShouldPreserveUsersAndDefaultVersion()
    {
        string databasePath = CreateTemporaryDatabasePath();

        try
        {
            CreateOldRecipesTable(databasePath);
            CreateOldUsersTable(databasePath);
            int userId = InsertOldUser(databasePath);

            DatabaseMigrator migrator = new DatabaseMigrator(databasePath);
            migrator.ApplyMigrations();

            Assert.True(MigrationWasRecorded(databasePath, 8));
            Assert.True(ColumnExists(databasePath, "Users", "SecurityVersion"));
            AssertOldUserWasPreservedWithDefaultSecurityVersion(databasePath, userId);
        }
        finally
        {
            DeleteDatabaseFile(databasePath);
        }
    }

    [Fact]
    public void Constructor_ShouldStoreMigrationValues()
    {
        DatabaseMigration migration = new DatabaseMigration(7, "Test migration", "SELECT 1;");

        Assert.Equal(7, migration.Version);
        Assert.Equal("Test migration", migration.Name);
        Assert.Equal("SELECT 1;", migration.Sql);
    }

    private static void CreateOldRecipesTable(string databasePath)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Recipes (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL,
                SourceUrl TEXT NOT NULL,
                SavedAt TEXT NOT NULL,
                Notes TEXT NULL
            );
            """;

        command.ExecuteNonQuery();
    }

    private static int InsertOldRecipe(string databasePath)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Recipes (Name, SourceUrl, SavedAt, Notes)
            VALUES (@Name, @SourceUrl, @SavedAt, @Notes);

            SELECT last_insert_rowid();
            """;

        command.Parameters.AddWithValue("@Name", "Existing recipe");
        command.Parameters.AddWithValue("@SourceUrl", "https://example.com/existing-recipe");
        command.Parameters.AddWithValue("@SavedAt", "2026-09-01T10:00:00.0000000Z");
        command.Parameters.AddWithValue("@Notes", "Existing notes");

        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static void AssertOldRecipeWasPreserved(string databasePath, int recipeId)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT Name, SourceUrl, SavedAt, Notes
            FROM Recipes
            WHERE Id = @Id;
            """;
        command.Parameters.AddWithValue("@Id", recipeId);

        using SqliteDataReader reader = command.ExecuteReader();

        Assert.True(reader.Read());
        Assert.Equal("Existing recipe", reader.GetString(0));
        Assert.Equal("https://example.com/existing-recipe", reader.GetString(1));
        Assert.Equal("2026-09-01T10:00:00.0000000Z", reader.GetString(2));
        Assert.Equal("Existing notes", reader.GetString(3));
        Assert.False(reader.Read());
    }

    private static void CreateOldUsersTable(string databasePath)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Email TEXT NOT NULL COLLATE NOCASE,
                PasswordHash TEXT NOT NULL,
                PasswordSalt TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                EmailVerifiedAtUtc TEXT NULL,
                PreferredCulture TEXT NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    private static int InsertOldUser(string databasePath, string email = "anca@example.com")
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Users (
                Email,
                PasswordHash,
                PasswordSalt,
                CreatedAt,
                EmailVerifiedAtUtc,
                PreferredCulture)
            VALUES (@Email, @PasswordHash, @PasswordSalt, @CreatedAt, @EmailVerifiedAtUtc, @PreferredCulture);

            SELECT last_insert_rowid();
            """;
        command.Parameters.AddWithValue("@Email", email);
        command.Parameters.AddWithValue("@PasswordHash", "hash");
        command.Parameters.AddWithValue("@PasswordSalt", "salt");
        command.Parameters.AddWithValue("@CreatedAt", "2026-09-01T10:00:00.0000000Z");
        command.Parameters.AddWithValue("@EmailVerifiedAtUtc", "2026-09-02T10:00:00.0000000Z");
        command.Parameters.AddWithValue("@PreferredCulture", "ro-RO");

        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static void AssertOldUserWasPreservedWithDefaultSecurityVersion(
        string databasePath,
        int userId)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT Email, PasswordHash, PasswordSalt, CreatedAt, EmailVerifiedAtUtc, PreferredCulture,
                   SecurityVersion
            FROM Users
            WHERE Id = @Id;
            """;
        command.Parameters.AddWithValue("@Id", userId);

        using SqliteDataReader reader = command.ExecuteReader();

        Assert.True(reader.Read());
        Assert.Equal("anca@example.com", reader.GetString(0));
        Assert.Equal("hash", reader.GetString(1));
        Assert.Equal("salt", reader.GetString(2));
        Assert.Equal("2026-09-01T10:00:00.0000000Z", reader.GetString(3));
        Assert.Equal("2026-09-02T10:00:00.0000000Z", reader.GetString(4));
        Assert.Equal("ro-RO", reader.GetString(5));
        Assert.Equal(1L, reader.GetInt64(6));
        Assert.False(reader.Read());
    }

    private static bool MigrationWasRecorded(string databasePath, int version)
    {
        return MigrationRecordCount(databasePath, version) == 1;
    }

    private static long MigrationRecordCount(string databasePath, int version)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
            FROM SchemaMigrations
            WHERE Version = @Version;
            """;
        command.Parameters.AddWithValue("@Version", version);

        long count = (long)(command.ExecuteScalar() ?? 0);

        return count;
    }

    private static bool ColumnExists(string databasePath, string tableName, string columnName)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({tableName});";

        using SqliteDataReader reader = command.ExecuteReader();

        while (reader.Read())
        {
            if (reader.GetString(reader.GetOrdinal("name")) == columnName)
            {
                return true;
            }
        }

        return false;
    }

    private static bool SourceUrlIsNullable(string databasePath)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info(Recipes);";
        using SqliteDataReader reader = command.ExecuteReader();

        while (reader.Read())
        {
            if (reader.GetString(reader.GetOrdinal("name")) == "SourceUrl")
            {
                return reader.GetInt32(reader.GetOrdinal("notnull")) == 0;
            }
        }

        return false;
    }

    private static object? InsertRecipeWithNullSourceUrl(string databasePath)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Recipes (Name, SourceUrl, SavedAt, Status)
            VALUES ('No source', NULL, @SavedAt, 0);
            SELECT SourceUrl FROM Recipes WHERE Id = last_insert_rowid();
            """;
        command.Parameters.AddWithValue("@SavedAt", DateTime.UtcNow.ToString("O"));
        return command.ExecuteScalar();
    }

    private static List<string> ReadForeignKeyCheck(string databasePath)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_key_check;";
        using SqliteDataReader reader = command.ExecuteReader();
        List<string> errors = [];
        while (reader.Read())
        {
            errors.Add(reader.GetString(0));
        }

        return errors;
    }

    private static bool TableExists(string databasePath, string tableName)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'table'
            AND name = @TableName;
            """;
        command.Parameters.AddWithValue("@TableName", tableName);

        long count = (long)(command.ExecuteScalar() ?? 0);

        return count == 1;
    }

    private static bool IndexExists(string databasePath, string indexName)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'index'
            AND name = @IndexName;
            """;
        command.Parameters.AddWithValue("@IndexName", indexName);

        long count = (long)(command.ExecuteScalar() ?? 0);

        return count == 1;
    }

    private static void CreateTokenTableBeforeMigration9(string databasePath)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE UserEmailTokens (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UserId INTEGER NOT NULL,
                Purpose INTEGER NOT NULL,
                TokenHash BLOB NOT NULL,
                TargetEmail TEXT NOT NULL COLLATE NOCASE,
                Culture TEXT NOT NULL,
                CreatedAtUtc TEXT NOT NULL,
                ExpiresAtUtc TEXT NOT NULL,
                UsedAtUtc TEXT NULL,
                RevokedAtUtc TEXT NULL,
                FOREIGN KEY (UserId) REFERENCES Users(Id) ON DELETE CASCADE,
                CHECK (Purpose IN (1, 2)),
                CHECK (length(TokenHash) = 32)
            );

            CREATE UNIQUE INDEX IX_UserEmailTokens_TokenHash
                ON UserEmailTokens (TokenHash);

            CREATE UNIQUE INDEX IX_UserEmailTokens_ActivePurpose
                ON UserEmailTokens (UserId, Purpose)
                WHERE UsedAtUtc IS NULL AND RevokedAtUtc IS NULL;

            CREATE INDEX IX_UserEmailTokens_UserPurposeExpiry
                ON UserEmailTokens (UserId, Purpose, ExpiresAtUtc);
            """;
        command.ExecuteNonQuery();
    }

    private static List<object?[]> InsertTokensBeforeMigration9(string databasePath, int userId)
    {
        InsertToken(databasePath, userId, 1, CreateTokenHash(1), usedAtUtc: "2026-11-01T10:00:00.0000000Z");
        InsertToken(databasePath, userId, 1, CreateTokenHash(2), usedAtUtc: null);
        InsertToken(databasePath, userId, 2, CreateTokenHash(3), usedAtUtc: null, revokedAtUtc: "2026-11-02T10:00:00.0000000Z");
        InsertToken(databasePath, userId, 2, CreateTokenHash(4), usedAtUtc: null);

        return ReadTokens(databasePath);
    }

    private static void InsertToken(
        string databasePath,
        int userId,
        int purpose,
        byte[] tokenHash,
        string? usedAtUtc,
        string? revokedAtUtc = null)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO UserEmailTokens (
                UserId, Purpose, TokenHash, TargetEmail, Culture,
                CreatedAtUtc, ExpiresAtUtc, UsedAtUtc, RevokedAtUtc)
            VALUES (
                @UserId, @Purpose, @TokenHash, @TargetEmail, @Culture,
                @CreatedAtUtc, @ExpiresAtUtc, @UsedAtUtc, @RevokedAtUtc);
            """;
        command.Parameters.AddWithValue("@UserId", userId);
        command.Parameters.AddWithValue("@Purpose", purpose);
        command.Parameters.AddWithValue("@TokenHash", tokenHash);
        command.Parameters.AddWithValue("@TargetEmail", "anca@example.com");
        command.Parameters.AddWithValue("@Culture", "ro-RO");
        command.Parameters.AddWithValue("@CreatedAtUtc", "2026-10-31T10:00:00.0000000Z");
        command.Parameters.AddWithValue("@ExpiresAtUtc", "2026-11-30T10:00:00.0000000Z");
        command.Parameters.AddWithValue("@UsedAtUtc", (object?)usedAtUtc ?? DBNull.Value);
        command.Parameters.AddWithValue("@RevokedAtUtc", (object?)revokedAtUtc ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    private static List<object?[]> ReadTokens(string databasePath)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, UserId, Purpose, TokenHash, TargetEmail, Culture,
                   CreatedAtUtc, ExpiresAtUtc, UsedAtUtc, RevokedAtUtc
            FROM UserEmailTokens
            ORDER BY Id;
            """;

        using SqliteDataReader reader = command.ExecuteReader();
        List<object?[]> rows = [];

        while (reader.Read())
        {
            object?[] row = new object?[reader.FieldCount];
            reader.GetValues(row!);
            rows.Add(row);
        }

        return rows;
    }

    private static byte[] CreateTokenHash(byte marker)
    {
        byte[] tokenHash = new byte[32];
        tokenHash[0] = marker;
        return tokenHash;
    }

    private static void DeleteUser(string databasePath, int userId)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA foreign_keys = ON;
            DELETE FROM Users WHERE Id = @Id;
            """;
        command.Parameters.AddWithValue("@Id", userId);
        command.ExecuteNonQuery();
    }

    private static string ReadTableSql(string databasePath, string tableName)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT sql
            FROM sqlite_master
            WHERE type = 'table'
            AND name = @TableName;
            """;
        command.Parameters.AddWithValue("@TableName", tableName);

        return (string)command.ExecuteScalar()!;
    }

    private static string CreateTemporaryDatabasePath()
    {
        return Path.Combine(Path.GetTempPath(), $"recipes-{Guid.NewGuid()}.db");
    }

    private static void DeleteDatabaseFile(string databasePath)
    {
        if (File.Exists(databasePath))
        {
            File.Delete(databasePath);
        }
    }
}

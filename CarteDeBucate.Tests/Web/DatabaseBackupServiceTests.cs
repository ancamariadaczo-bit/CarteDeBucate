using CarteDeBucate.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

public sealed class DatabaseBackupServiceTests : IDisposable
{
    private readonly string _contentRoot = Path.Combine(
        Path.GetTempPath(),
        $"cdb-backup-tests-{Guid.NewGuid():N}");

    private string BackupDirectory => Path.Combine(_contentRoot, "Backups");

    public DatabaseBackupServiceTests()
    {
        Directory.CreateDirectory(_contentRoot);
    }

    [Fact]
    public async Task CreateBackupAsync_ShouldWriteACopyOfTheDatabaseToTheBackupsFolder()
    {
        string databasePath = CreateDatabaseWithRecipe("Ciorba de perisoare");
        DatabaseBackupService service = CreateService(databasePath);

        await service.CreateBackupAsync(CancellationToken.None);

        string backupPath = Assert.Single(Directory.GetFiles(BackupDirectory));
        Assert.Matches(@"recipes-\d{4}-\d{2}-\d{2}-\d{2}-\d{2}-\d{2}\.db$", backupPath);
        Assert.Equal("Ciorba de perisoare", ReadRecipeName(backupPath));
    }

    [Fact]
    public async Task CreateBackupAsync_WhenDatabaseIsMissing_ShouldThrow()
    {
        DatabaseBackupService service = CreateService(
            Path.Combine(_contentRoot, "missing.db"));

        await Assert.ThrowsAsync<SqliteException>(
            () => service.CreateBackupAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CreateBackupAsync_WhenCopyFails_ShouldThrowAndLeaveNoPartialFile()
    {
        // A file that is not a database opens, but fails once the copy starts,
        // after the temporary backup file has been created.
        string databasePath = Path.Combine(_contentRoot, "recipes.db");
        File.WriteAllText(databasePath, new string('x', 4096));
        DatabaseBackupService service = CreateService(databasePath);

        await Assert.ThrowsAsync<SqliteException>(
            () => service.CreateBackupAsync(CancellationToken.None));

        Assert.Empty(Directory.GetFiles(BackupDirectory));
    }

    [Fact]
    public void DeleteOldBackups_WithoutBackupsFolder_ShouldDoNothing()
    {
        DatabaseBackupService service = CreateService(Path.Combine(_contentRoot, "recipes.db"));

        service.DeleteOldBackups();

        Assert.False(Directory.Exists(BackupDirectory));
    }

    [Fact]
    public void DeleteOldBackups_ShouldDeleteOnlyDatabaseBackupsOlderThanSevenDays()
    {
        Directory.CreateDirectory(BackupDirectory);
        string oldBackup = CreateFile("recipes-old.db", DateTime.UtcNow.AddDays(-8));
        string recentBackup = CreateFile("recipes-recent.db", DateTime.UtcNow.AddDays(-6));
        string oldOtherFile = CreateFile("notes.txt", DateTime.UtcNow.AddDays(-30));
        DatabaseBackupService service = CreateService(Path.Combine(_contentRoot, "recipes.db"));

        service.DeleteOldBackups();

        Assert.False(File.Exists(oldBackup));
        Assert.True(File.Exists(recentBackup));
        Assert.True(File.Exists(oldOtherFile));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_contentRoot, recursive: true);
    }

    private DatabaseBackupService CreateService(string databasePath)
    {
        return new DatabaseBackupService(
            NullLogger<DatabaseBackupService>.Instance,
            databasePath,
            new TestWebHostEnvironment(_contentRoot));
    }

    private string CreateDatabaseWithRecipe(string recipeName)
    {
        string databasePath = Path.Combine(_contentRoot, "recipes.db");

        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "CREATE TABLE Recipes (Name TEXT NOT NULL); INSERT INTO Recipes (Name) VALUES ($name);";
        command.Parameters.AddWithValue("$name", recipeName);
        command.ExecuteNonQuery();

        return databasePath;
    }

    private static string? ReadRecipeName(string databasePath)
    {
        using SqliteConnection connection = new SqliteConnection(
            $"Data Source={databasePath};Mode=ReadOnly");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT Name FROM Recipes";

        return command.ExecuteScalar() as string;
    }

    private string CreateFile(string fileName, DateTime lastWriteTimeUtc)
    {
        string path = Path.Combine(BackupDirectory, fileName);
        File.WriteAllText(path, "backup");
        File.SetLastWriteTimeUtc(path, lastWriteTimeUtc);

        return path;
    }

    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public TestWebHostEnvironment(string contentRootPath)
        {
            ContentRootPath = contentRootPath;
        }

        public string ApplicationName { get; set; } = "CarteDeBucate.Tests";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        public string ContentRootPath { get; set; }

        public string EnvironmentName { get; set; } = "Testing";

        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        public string WebRootPath { get; set; } = string.Empty;
    }
}

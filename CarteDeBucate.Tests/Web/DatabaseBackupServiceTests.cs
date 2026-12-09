using CarteDeBucate.Web.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

public sealed class DatabaseBackupServiceTests
{
    [Theory]
    [InlineData("Development", "database")]
    [InlineData("Testing", "database")]
    [InlineData("Production", "content")]
    public async Task CreateBackupAsync_WhenConfigured_ShouldUseTheEnvironmentBackupDirectory(
        string environmentName, string expectedParent)
    {
        using AccountRecoveryFixture fixture = new();
        string databaseDirectory = Directory.CreateDirectory(Path.Combine(fixture.DirectoryPath, "database")).FullName;
        string contentRoot = Directory.CreateDirectory(Path.Combine(fixture.DirectoryPath, "content")).FullName;
        string databasePath = Path.Combine(databaseDirectory, "recipes.db");
        AppServiceFactory.EnsureDatabaseIsUpToDate(databasePath);
        Guid lineage = new DatabaseMigrator(databasePath).BootstrapLineage();
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environmentName,
            ContentRootPath = contentRoot
        });
        DatabaseBackupService service = new(NullLogger<DatabaseBackupService>.Instance,
            databasePath, builder.Environment);

        await service.CreateBackupAsync(CancellationToken.None);

        string expected = Path.Combine(fixture.DirectoryPath, expectedParent, "Backups");
        string other = Path.Combine(expectedParent == "database" ? contentRoot : databaseDirectory, "Backups");
        string backupPath = Assert.Single(Directory.GetFiles(expected, "*.db"));
        Assert.False(Directory.Exists(other));
        using SqliteConnection backup = new(new SqliteConnectionStringBuilder
        {
            DataSource = backupPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString());
        backup.Open();
        using SqliteCommand command = backup.CreateCommand();
        command.CommandText = "SELECT LineageUuid FROM DatabaseMetadata;";
        Assert.Equal(lineage.ToString("D"), command.ExecuteScalar());
    }
}

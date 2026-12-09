internal sealed class AccountRecoveryFixture : IDisposable
{
    internal string DirectoryPath { get; } = Directory.CreateTempSubdirectory("cdb-recovery-").FullName;
    internal string DatabasePath => Path.Combine(DirectoryPath, "recipes.db");
    internal string PhotoRoot => Path.Combine(DirectoryPath, "recipe-photos");
    internal string RecoveryPath => Path.Combine(DirectoryPath, "account-recovery");
    internal string RegisterPath => Path.Combine(RecoveryPath, "deletions.json");
    internal string PhotoMarkerPath => Path.Combine(PhotoRoot, ".account-recovery-root.json");
    internal string InstallationPath => Path.Combine(DirectoryPath, ".account-recovery-installation.json");

    internal AccountRecoveryStorage Storage(DurableFiles? files = null) =>
        files is null
            ? new AccountRecoveryStorage(DatabasePath, PhotoRoot)
            : new AccountRecoveryStorage(DatabasePath, PhotoRoot, files);

    public void Dispose() => Directory.Delete(DirectoryPath, recursive: true);
}

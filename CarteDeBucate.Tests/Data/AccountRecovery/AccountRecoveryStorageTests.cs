using Microsoft.Data.Sqlite;

public sealed class AccountRecoveryStorageTests
{
    [Fact]
    public async Task Bootstrap_WhenDatabaseIsIndependentOrCopied_ShouldPinTheCorrectLineage()
    {
        using AccountRecoveryFixture original = new();
        using AccountRecoveryFixture independent = new();
        using AccountRecoveryFixture copy = new();
        AccountRecoveryStorage source = original.Storage();
        Guid sourceLineage = source.Bootstrap();

        Assert.NotEqual(sourceLineage, independent.Storage().Bootstrap());

        using (SqliteConnection connection = new(SqliteConnectionStringFactory.Create(original.DatabasePath)))
        using (SqliteConnection backup = new(SqliteConnectionStringFactory.Create(copy.DatabasePath)))
        {
            connection.Open();
            backup.Open();
            connection.BackupDatabase(backup);
            using SqliteCommand check = backup.CreateCommand();
            check.CommandText = "PRAGMA integrity_check;";
            Assert.Equal("ok", check.ExecuteScalar());
            check.CommandText = "PRAGMA foreign_key_check;";
            using SqliteDataReader foreignKeys = check.ExecuteReader();
            Assert.False(foreignKeys.Read());
        }

        Assert.Equal(sourceLineage, copy.Storage().Bootstrap());
        using AccountRecoveryDeployment originalDeployment = source.OpenDeployment();
        using AccountRecoveryDeployment copyDeployment = copy.Storage().OpenDeployment();
        DeletionRegister initial = await originalDeployment.Register.ReadValidatedAsync(CancellationToken.None);
        DeletionRegister copied = await copyDeployment.Register.ReadValidatedAsync(CancellationToken.None);
        Assert.Equal(initial.LineageUuid, copied.LineageUuid);
        Assert.NotEqual(initial.PhotoRootUuid, copied.PhotoRootUuid);
        Assert.Empty(copied.Entries);
    }

    [Theory]
    [InlineData("initialization.json", false)]
    [InlineData("initialization.json", true)]
    [InlineData(".account-recovery-root.json", false)]
    [InlineData(".account-recovery-root.json", true)]
    [InlineData("deletions.json", false)]
    [InlineData("deletions.json", true)]
    [InlineData(".account-recovery-enrolled.json", false)]
    public async Task Bootstrap_WhenInterrupted_ShouldResumeWithoutChangingPublishedIdentities(
        string fileName, bool published)
    {
        using AccountRecoveryFixture fixture = new();
        AccountRecoveryStorage interrupted = fixture.Storage(new BootstrapInterruption(fileName, published));
        Assert.Throws<IOException>(() => interrupted.Bootstrap());
        Guid originalLineage = new DatabaseMigrator(fixture.DatabasePath).ReadLineage();
        byte[]? intent = File.Exists(fixture.IntentPath) ? File.ReadAllBytes(fixture.IntentPath) : null;
        byte[]? photoMarker = File.Exists(fixture.PhotoMarkerPath) ? File.ReadAllBytes(fixture.PhotoMarkerPath) : null;
        byte[]? register = File.Exists(fixture.RegisterPath) ? File.ReadAllBytes(fixture.RegisterPath) : null;

        Assert.ThrowsAny<IOException>(() => interrupted.OpenDeployment());

        AccountRecoveryStorage recovered = fixture.Storage();
        Assert.Equal(originalLineage, recovered.Bootstrap());
        if (intent is not null)
        {
            Assert.Equal(intent, File.ReadAllBytes(fixture.IntentPath));
        }

        if (photoMarker is not null)
        {
            Assert.Equal(photoMarker, File.ReadAllBytes(fixture.PhotoMarkerPath));
        }

        if (register is not null)
        {
            Assert.Equal(register, File.ReadAllBytes(fixture.RegisterPath));
        }

        using AccountRecoveryDeployment deployment = recovered.OpenDeployment();
        await deployment.ValidateStartupAsync(CancellationToken.None);
        DeletionRegister snapshot = await deployment.Register.ReadValidatedAsync(CancellationToken.None);
        Assert.Equal(originalLineage, snapshot.LineageUuid);
        Assert.Equal(0, snapshot.Revision);
        Assert.Empty(snapshot.Entries);
    }

    [Fact]
    public async Task Bootstrap_WhenCompletionWasDurableBeforeInterruption_ShouldRejectEnrollmentRetry()
    {
        using AccountRecoveryFixture fixture = new();
        AccountRecoveryStorage storage = fixture.Storage(new BootstrapInterruption(
            ".account-recovery-enrolled.json", afterPublication: true));

        Assert.Throws<IOException>(() => storage.Bootstrap());
        Assert.Throws<InvalidOperationException>(() => storage.Bootstrap());
        using AccountRecoveryDeployment deployment = storage.OpenDeployment();
        await deployment.ValidateStartupAsync(CancellationToken.None);
    }

    [Theory]
    [InlineData("directory")]
    [InlineData("register")]
    [InlineData("database")]
    [InlineData("photo root")]
    [InlineData("lock")]
    public async Task Startup_WhenEnrolledStateIsLost_ShouldRefuseToRecreateIt(string lost)
    {
        using AccountRecoveryFixture fixture = new();
        AccountRecoveryStorage storage = fixture.Storage();
        storage.Bootstrap();

        string path = lost switch
        {
            "directory" => fixture.RecoveryPath,
            "register" => fixture.RegisterPath,
            "database" => fixture.DatabasePath,
            "lock" => Path.Combine(fixture.RecoveryPath, "maintenance.lock"),
            _ => fixture.PhotoRoot
        };
        bool directory = Directory.Exists(path);
        if (directory)
        {
            Directory.Delete(path, recursive: true);
        }
        else
        {
            File.Delete(path);
        }

        await Assert.ThrowsAnyAsync<IOException>(async () =>
        {
            using AccountRecoveryDeployment deployment = storage.OpenDeployment();
            await deployment.ValidateStartupAsync(CancellationToken.None);
        });
        if (lost == "directory")
        {
            Assert.Throws<InvalidDataException>(() => storage.Bootstrap());
        }
        else if (lost == "lock")
        {
            Assert.Throws<FileNotFoundException>(() => storage.Bootstrap());
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => storage.Bootstrap());
        }

        Assert.False(File.Exists(path));
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task UpdateAsync_WhenFilesystemFailsBeforeOrDuringPublication_ShouldBlockUncertainWrites()
    {
        foreach (string part in new[] { "write", "flush", "rename", "directory sync" })
        {
            using AccountRecoveryFixture fixture = new();
            AccountRecoveryStorage storage = fixture.Storage();
            storage.Bootstrap();
            Guid earlier = Guid.NewGuid();
            Guid next = Guid.NewGuid();
            DeletionRegister current;

            using (AccountRecoveryDeployment deployment = storage.OpenDeployment())
            {
                DeletionRegister empty = await deployment.Register.ReadValidatedAsync(CancellationToken.None);
                current = DeletionRegisterTests.Append(empty, earlier);
                Assert.Equal(DeletionRegisterUpdate.Committed,
                    await deployment.Register.UpdateAsync(0, current, CancellationToken.None));
            }

            DeletionRegister successor = DeletionRegisterTests.Append(current, next);
            bool uncertain = part is "rename" or "directory sync";
            using (AccountRecoveryDeployment deployment = fixture.Storage(new PublicationProbe(part)).OpenDeployment())
            {
                DeletionRegisterUpdate result = await deployment.Register.UpdateAsync(1, successor, CancellationToken.None);
                Assert.Equal(uncertain ? DeletionRegisterUpdate.Uncertain : DeletionRegisterUpdate.FailedBeforeCommit, result);
                if (uncertain)
                {
                    Assert.Equal(DeletionRegisterUpdate.Uncertain,
                        await deployment.Register.UpdateAsync(1, successor, CancellationToken.None));
                    await Assert.ThrowsAsync<IOException>(() =>
                        deployment.Register.ReadValidatedAsync(CancellationToken.None));
                    await Assert.ThrowsAsync<IOException>(() => deployment.ValidateStartupAsync(CancellationToken.None));
                }
                else
                {
                    DeletionRegister stillCurrent = await deployment.Register.ReadValidatedAsync(CancellationToken.None);
                    Assert.Equal(earlier, Assert.Single(stillCurrent.Entries).AccountUuid);
                }
            }

            using AccountRecoveryDeployment reopened = storage.OpenDeployment();
            DeletionRegister recorded = await reopened.Register.ReadValidatedAsync(CancellationToken.None);
            Assert.Contains(recorded.Entries, entry => entry.AccountUuid == earlier);
            Assert.Equal(part == "directory sync", recorded.Entries.Any(entry => entry.AccountUuid == next));
        }
    }

    [Fact]
    public async Task Startup_WhenRegisterIsCorruptedOrRolledBackWithinTheLease_ShouldFailClosed()
    {
        using AccountRecoveryFixture fixture = new();
        AccountRecoveryStorage storage = fixture.Storage();
        storage.Bootstrap();
        byte[] startingBytes = File.ReadAllBytes(fixture.RegisterPath);
        using AccountRecoveryDeployment deployment = storage.OpenDeployment();
        DeletionRegister empty = await deployment.Register.ReadValidatedAsync(CancellationToken.None);
        Assert.Equal(DeletionRegisterUpdate.Committed,
            await deployment.Register.UpdateAsync(0, DeletionRegisterTests.Append(empty, Guid.NewGuid()),
                CancellationToken.None));
        byte[] currentBytes = File.ReadAllBytes(fixture.RegisterPath);
        File.WriteAllBytes(fixture.RegisterPath, startingBytes);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            deployment.Register.ReadValidatedAsync(CancellationToken.None));
        File.WriteAllBytes(fixture.RegisterPath, currentBytes);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            deployment.ValidateStartupAsync(CancellationToken.None));
        File.WriteAllText(fixture.RegisterPath, "{}");
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            deployment.Register.ReadValidatedAsync(CancellationToken.None));
    }

    [Fact]
    public void Delete_WhenFileIsRemoved_ShouldSyncTheContainingDirectory()
    {
        using AccountRecoveryFixture fixture = new();
        string path = Path.Combine(fixture.DirectoryPath, "old.json");
        File.WriteAllText(path, "{}");
        PublicationProbe files = new("directory sync");

        Assert.Throws<IOException>(() => files.Delete(path));
        Assert.False(File.Exists(path));
        new DurableFiles().Delete(path);
    }

    [Fact]
    public void OpenDeployment_WhenDatabaseIsFromADifferentLineage_ShouldRefuseAccess()
    {
        using AccountRecoveryFixture original = new();
        using AccountRecoveryFixture other = new();
        AccountRecoveryStorage storage = original.Storage();
        storage.Bootstrap();
        other.Storage().Bootstrap();
        File.Copy(other.DatabasePath, original.DatabasePath, overwrite: true);

        Assert.Throws<InvalidDataException>(() => storage.OpenDeployment());
    }

    private sealed class BootstrapInterruption(string fileName, bool afterPublication) : DurableFiles
    {
        internal override void Replace(string path, ReadOnlySpan<byte> content)
        {
            bool interrupt = Path.GetFileName(path) == fileName;
            if (interrupt && !afterPublication)
            {
                throw new IOException("Bootstrap interrupted before publication.");
            }

            base.Replace(path, content);
            if (interrupt)
            {
                throw new IOException("Bootstrap interrupted after publication.");
            }
        }
    }

    internal sealed class PublicationProbe(string boundary, Action? interrupt = null) : DurableFiles
    {
        private bool _registerWasRenamed;

        internal override void Write(FileStream stream, ReadOnlySpan<byte> content)
        {
            Hit("write");
            base.Write(stream, content);
        }

        internal override void Flush(FileStream stream)
        {
            Hit("flush");
            base.Flush(stream);
        }

        internal override void Rename(string source, string destination)
        {
            Hit("rename");
            base.Rename(source, destination);
            _registerWasRenamed = true;
            Hit("after rename");
        }

        internal override void SyncDirectory(string path)
        {
            Hit("directory sync");
            base.SyncDirectory(path);
            if (_registerWasRenamed)
            {
                Hit("after directory sync");
            }
        }

        private void Hit(string stage)
        {
            if (stage == boundary)
            {
                if (interrupt is null)
                {
                    throw new IOException("Injected recovery I/O error.");
                }

                interrupt();
            }
        }
    }
}

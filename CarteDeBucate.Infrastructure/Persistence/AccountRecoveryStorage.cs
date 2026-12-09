using System.Text.Json;
using Microsoft.Win32.SafeHandles;

public sealed class AccountRecoveryStorage
{
    private readonly DurableFiles _files;
    private readonly string _databasePath;
    private readonly string _databaseDirectory;
    private readonly string _photoRoot;
    private readonly string _directory;
    private readonly string _lockPath;
    private readonly string _registerPath;
    private readonly string _restorePath;
    private readonly string _intentPath;
    private readonly string _photoMarkerPath;
    private readonly string _enrollmentPath;

    public AccountRecoveryStorage(string databasePath, string photoRoot)
        : this(databasePath, photoRoot, new DurableFiles())
    {
    }

    internal AccountRecoveryStorage(string databasePath, string photoRoot, DurableFiles files)
    {
        _files = files;
        _databasePath = Path.GetFullPath(databasePath);
        _databaseDirectory = Path.GetDirectoryName(_databasePath)!;
        _photoRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(photoRoot));
        _directory = Path.Combine(_databaseDirectory, "account-recovery");
        _lockPath = Path.Combine(_directory, "maintenance.lock");
        _registerPath = Path.Combine(_directory, "deletions.json");
        _restorePath = Path.Combine(_directory, "restore.json");
        _intentPath = Path.Combine(_directory, "initialization.json");
        _photoMarkerPath = Path.Combine(_photoRoot, RecipePhotoStorageLayout.RootMarkerFileName);
        _enrollmentPath = Path.Combine(_databaseDirectory, ".account-recovery-enrolled.json");

        if (_photoRoot == _databaseDirectory || _photoRoot == _directory ||
            _photoRoot.StartsWith(_directory + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("Photo storage needs a separate directory.", nameof(photoRoot));
        }
    }

    public Guid Bootstrap() => Bootstrap(requireEmptyStorage: false);

    public void BootstrapEmptyStorage()
    {
        if (DurableFiles.Exists(_directory, directory: true) || HasDatabaseOrPhotos())
        {
            return;
        }

        Bootstrap(requireEmptyStorage: true);
    }

    private Guid Bootstrap(bool requireEmptyStorage)
    {
        DurableFiles.RequireDirectory(_databaseDirectory);
        if (!DurableFiles.Exists(_directory, directory: true) &&
            (DurableFiles.Exists(_enrollmentPath) || DurableFiles.Exists(_photoMarkerPath)))
        {
            throw new InvalidDataException("Account recovery state is missing from an enrolled volume.");
        }

        _files.EnsurePrivateDirectory(_directory);
        using SafeFileHandle ownership = _files.AcquireLock(_lockPath,
            create: !DurableFiles.Exists(_enrollmentPath));
        if (requireEmptyStorage && (HasDatabaseOrPhotos() ||
            DurableFiles.Exists(_intentPath) || DurableFiles.Exists(_registerPath)))
        {
            throw new InvalidDataException("Automatic account recovery bootstrap requires empty storage.");
        }

        if (DurableFiles.Exists(_enrollmentPath))
        {
            throw new InvalidOperationException("This database directory is already enrolled in account recovery.");
        }

        if (DurableFiles.Exists(_restorePath))
        {
            throw new InvalidOperationException("Account recovery has an incomplete restore.");
        }

        string photoParent = Path.GetDirectoryName(_photoRoot)
            ?? throw new InvalidOperationException("The photo root must have a parent directory.");
        bool photoRootExists = DurableFiles.Exists(_photoRoot, directory: true);
        DurableFiles.RequireDirectory(photoParent);

        DatabaseMigrator migrator = new(_databasePath);
        RecoveryIdentity identity;
        if (DurableFiles.Exists(_intentPath))
        {
            identity = ReadIdentity(_intentPath);
            RecoveryJson.Require(ReadDatabaseLineage(migrator) == identity.LineageUuid);
        }
        else
        {
            if (DurableFiles.Exists(_registerPath) || DurableFiles.Exists(_photoMarkerPath))
            {
                throw new InvalidDataException("Recovery artifacts exist without their initialization intent.");
            }

            _ = DurableFiles.Exists(_databasePath);
            AppServiceFactory.EnsureDatabaseIsUpToDate(_databasePath);
            identity = new RecoveryIdentity(migrator.BootstrapLineage(), Guid.NewGuid());
            _files.SyncDirectory(_databaseDirectory);
        }

        bool registerExists = DurableFiles.Exists(_registerPath);
        if (DurableFiles.Exists(_photoMarkerPath))
        {
            RecoveryJson.Require(ReadPhotoMarker() == identity.PhotoRootUuid);
        }
        else if (registerExists)
        {
            throw new InvalidDataException("The published register has no photo root marker.");
        }

        byte[] registerBytes;
        if (registerExists)
        {
            registerBytes = DurableFiles.ReadPrivateFile(_registerPath);
            DeletionRegister register = DeletionRegisterJson.Read(registerBytes);
            RecoveryJson.Require(register.LineageUuid == identity.LineageUuid &&
                register.PhotoRootUuid == identity.PhotoRootUuid && register.Revision == 0);
        }
        else
        {
            DeletionRegister initial = new(identity.LineageUuid, identity.PhotoRootUuid, 0, []);
            registerBytes = DeletionRegisterJson.Write(initial);
        }

        // A prior attempt may have made a name visible before its directory sync completed.
        // Before enrollment, explicitly republish only artifacts verified to belong to this intent.
        _files.Replace(_intentPath, WriteIdentity(identity));

        if (!photoRootExists)
        {
            _files.EnsurePrivateDirectory(_photoRoot);
        }
        else
        {
            _files.SyncDirectory(photoParent);
        }

        _files.Replace(_photoMarkerPath, JsonSerializer.SerializeToUtf8Bytes(new
        {
            formatVersion = RecoveryJson.Version,
            photoRootUuid = identity.PhotoRootUuid
        }));
        _files.Replace(_registerPath, registerBytes);

        _files.Replace(_enrollmentPath, WriteIdentity(identity));
        return identity.LineageUuid;
    }

    public AccountRecoveryDeployment OpenDeployment()
    {
        DurableFiles.RequireRecoveryDirectory(_directory);
        SafeFileHandle ownership = _files.AcquireLock(_lockPath, create: false);
        try
        {
            if (DurableFiles.Exists(_restorePath))
            {
                throw new InvalidDataException("Account recovery has an incomplete restore.");
            }

            RecoveryIdentity enrolled = ReadIdentity(_enrollmentPath);
            DurableFiles.RequireDirectory(_photoRoot);
            RecoveryJson.Require(ReadPhotoMarker() == enrolled.PhotoRootUuid);
            RecoveryJson.Require(ReadDatabaseLineage(new DatabaseMigrator(_databasePath)) == enrolled.LineageUuid);

            return new AccountRecoveryDeployment(ownership,
                new LocalDeletionRegister(_registerPath, enrolled.LineageUuid, enrolled.PhotoRootUuid, _files));
        }
        catch
        {
            ownership.Dispose();
            throw;
        }
    }

    private bool HasDatabaseOrPhotos() =>
        DurableFiles.Exists(_databasePath) ||
        DurableFiles.Exists(_databasePath + "-wal") ||
        DurableFiles.Exists(_databasePath + "-shm") ||
        DurableFiles.Exists(_databasePath + "-journal") ||
        DurableFiles.Exists(_enrollmentPath) ||
        DurableFiles.Exists(_photoRoot, directory: true);

    private Guid ReadDatabaseLineage(DatabaseMigrator migrator)
    {
        if (!DurableFiles.Exists(_databasePath))
        {
            throw new FileNotFoundException("The account recovery database is missing.");
        }

        return migrator.ReadLineage();
    }

    private Guid ReadPhotoMarker()
    {
        using JsonDocument document = RecoveryJson.Parse(DurableFiles.ReadPrivateFile(_photoMarkerPath));
        var fields = RecoveryJson.Fields(document.RootElement, "formatVersion", "photoRootUuid");
        RecoveryJson.Require(RecoveryJson.ReadLong(fields["formatVersion"]) == RecoveryJson.Version);
        return RecoveryJson.ReadUuid(fields["photoRootUuid"]);
    }

    private static RecoveryIdentity ReadIdentity(string path)
    {
        using JsonDocument document = RecoveryJson.Parse(DurableFiles.ReadPrivateFile(path));
        var fields = RecoveryJson.Fields(document.RootElement, "formatVersion", "lineageUuid", "photoRootUuid");
        RecoveryJson.Require(RecoveryJson.ReadLong(fields["formatVersion"]) == RecoveryJson.Version);
        return new RecoveryIdentity(RecoveryJson.ReadUuid(fields["lineageUuid"]),
            RecoveryJson.ReadUuid(fields["photoRootUuid"]));
    }

    private static byte[] WriteIdentity(RecoveryIdentity identity) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            formatVersion = RecoveryJson.Version,
            lineageUuid = identity.LineageUuid,
            photoRootUuid = identity.PhotoRootUuid
        });

    private sealed record RecoveryIdentity(Guid LineageUuid, Guid PhotoRootUuid);
}

public sealed class AccountRecoveryDeployment : IDisposable
{
    private readonly SafeFileHandle _ownership;
    private readonly LocalDeletionRegister _register;

    internal AccountRecoveryDeployment(SafeFileHandle ownership, LocalDeletionRegister register)
    {
        _ownership = ownership;
        _register = register;
    }

    public IDeletionRegister Register => _register;

    public bool IsPublicationUncertain => _register.IsPublicationUncertain;

    public async Task ValidateStartupAsync(CancellationToken cancellationToken)
    {
        DeletionRegister register = await Register.ReadValidatedAsync(cancellationToken);
        // Replay must be available before the host can serve a database with recorded deletions.
        if (!register.Entries.IsEmpty)
        {
            throw new InvalidDataException("Account recovery requires offline deletion replay.");
        }
    }

    public void Dispose()
    {
        _register.Dispose();
        _ownership.Dispose();
    }
}

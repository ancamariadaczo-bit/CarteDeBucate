using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

internal class DurableFiles
{
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PrivateDirectory = PrivateFile | UnixFileMode.UserExecute;

    [SupportedOSPlatformGuard("linux")]
    [SupportedOSPlatformGuard("macos")]
    internal static bool IsSupported => OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    internal void EnsurePrivateDirectory(string path)
    {
        if (!IsSupported)
        {
            throw new PlatformNotSupportedException("Account recovery requires Linux or macOS.");
        }

        if (!Exists(path, directory: true))
        {
            Directory.CreateDirectory(path, PrivateDirectory);
        }

        RequirePrivate(path, PrivateDirectory);
        SyncDirectory(path);
        SyncDirectory(Path.GetDirectoryName(path)!);
    }

    internal static void RequireDirectory(string path)
    {
        if (!Exists(path, directory: true))
        {
            throw new DirectoryNotFoundException("An account recovery directory is missing.");
        }
    }

    internal static void RequireRecoveryDirectory(string path)
    {
        RequireDirectory(path);
        RequirePrivate(path, PrivateDirectory);
    }

    internal virtual void Replace(string path, ReadOnlySpan<byte> content)
    {
        string directory = Path.GetDirectoryName(path)!;
        string temporaryPath = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        bool temporaryCreated = false;
        bool replacementStarted = false;

        try
        {
            using (FileStream stream = OpenPrivateFile(temporaryPath, FileMode.CreateNew, FileShare.None))
            {
                temporaryCreated = true;
                Write(stream, content);
                Flush(stream);
            }

            replacementStarted = true;
            Rename(temporaryPath, path);
            SyncDirectory(directory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            if (temporaryCreated && !replacementStarted)
            {
                try
                {
                    Delete(temporaryPath);
                }
                catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
                {
                    exception = new AggregateException(exception, cleanupError);
                }
            }

            throw new DurablePublicationException(replacementStarted, exception);
        }
    }

    internal void Delete(string path)
    {
        File.Delete(path);
        SyncDirectory(Path.GetDirectoryName(path)!);
    }

    internal static byte[] ReadPrivateFile(string path)
    {
        if (!Exists(path))
        {
            throw new FileNotFoundException("An account recovery file is missing.");
        }

        RequirePrivate(path, PrivateFile);
        return File.ReadAllBytes(path);
    }

    internal static bool Exists(string path, bool directory = false)
    {
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }

        if (attributes.HasFlag(FileAttributes.ReparsePoint) ||
            attributes.HasFlag(FileAttributes.Directory) != directory)
        {
            throw new InvalidDataException("Unexpected file type in account recovery paths.");
        }

        return true;
    }

    internal SafeFileHandle AcquireLock(string path, bool create)
    {
        if (create && !Exists(path))
        {
            using (FileStream stream = OpenPrivateFile(path, FileMode.OpenOrCreate, FileShare.ReadWrite))
            {
                stream.Flush(flushToDisk: true);
            }

            SyncDirectory(Path.GetDirectoryName(path)!);
        }

        if (!Exists(path))
        {
            throw new FileNotFoundException("The account recovery lock file is missing.");
        }

        RequirePrivate(path, PrivateFile);
        const int readWrite = 2;
        SafeFileHandle ownership = OpenNative(path, readWrite,
            "Unable to open the account recovery lock file.");
        const int exclusive = 2;
        const int nonblocking = 4;
        if (NativeFlock(ownership, exclusive | nonblocking) == 0)
        {
            return ownership;
        }

        IOException error = NativeError("Unable to take exclusive account recovery ownership.");
        ownership.Dispose();
        throw error;
    }

    internal virtual void Write(FileStream stream, ReadOnlySpan<byte> content) => stream.Write(content);

    internal virtual void Flush(FileStream stream) => stream.Flush(flushToDisk: true);

    internal virtual void Rename(string source, string destination)
    {
        if (NativeRename(source, destination) != 0)
        {
            throw NativeError("Account recovery rename failed.");
        }
    }

    // Linux ARM uses different bits for O_DIRECTORY and O_NOFOLLOW.
    internal static (int Directory, int NoFollow) LinuxOpenFlags(Architecture architecture) =>
        architecture is Architecture.Arm or Architecture.Arm64
            ? (0x4000, 0x8000)
            : (0x10000, 0x20000);

    internal virtual void SyncDirectory(string path)
    {
        int openDirectory = OperatingSystem.IsLinux()
            ? LinuxOpenFlags(RuntimeInformation.ProcessArchitecture).Directory
            : 0x100000;
        using SafeFileHandle handle = OpenNative(path, openDirectory,
            "Unable to open the account recovery directory for sync.");
        if (NativeSync(handle) != 0)
        {
            throw NativeError("Account recovery directory sync failed.");
        }
    }

    private static SafeFileHandle OpenNative(string path, int flags, string message)
    {
        if (!IsSupported)
        {
            throw new PlatformNotSupportedException("Account recovery requires Linux or macOS.");
        }

        int noFollow = OperatingSystem.IsLinux()
            ? LinuxOpenFlags(RuntimeInformation.ProcessArchitecture).NoFollow
            : 0x100;
        int closeOnExec = OperatingSystem.IsLinux() ? 0x80000 : 0x1000000;
        int descriptor = NativeOpen(path, flags | noFollow | closeOnExec);
        if (descriptor < 0)
        {
            throw NativeError(message);
        }

        return new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
    }

    private static FileStream OpenPrivateFile(string path, FileMode mode, FileShare share)
    {
        if (!IsSupported)
        {
            throw new PlatformNotSupportedException("Account recovery requires Linux or macOS.");
        }

        return new FileStream(path, new FileStreamOptions
        {
            Mode = mode,
            Access = FileAccess.Write,
            Share = share,
            UnixCreateMode = PrivateFile
        });
    }

    private static void RequirePrivate(string path, UnixFileMode mode)
    {
        if (!IsSupported)
        {
            throw new PlatformNotSupportedException("Account recovery requires Linux or macOS.");
        }

        if (File.GetUnixFileMode(path) != mode)
        {
            throw new InvalidDataException("Account recovery file or directory permissions are invalid.");
        }
    }

    private static IOException NativeError(string message) =>
        new(message, new Win32Exception(Marshal.GetLastPInvokeError()));

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int NativeOpen([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "fsync", SetLastError = true)]
    private static extern int NativeSync(SafeFileHandle file);

    [DllImport("libc", EntryPoint = "rename", SetLastError = true)]
    private static extern int NativeRename(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string source,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination);

    [DllImport("libc", EntryPoint = "flock", SetLastError = true)]
    private static extern int NativeFlock(SafeFileHandle file, int operation);
}

internal sealed class DurablePublicationException(bool replacementStarted, Exception innerException)
    : IOException("Unable to publish account recovery data.", innerException)
{
    internal bool ReplacementStarted { get; } = replacementStarted;
}

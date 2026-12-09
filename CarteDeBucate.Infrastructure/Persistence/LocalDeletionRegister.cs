internal sealed class LocalDeletionRegister(
    string path,
    Guid lineageUuid,
    Guid photoRootUuid,
    DurableFiles files) : IDeletionRegister, IDisposable
{
    private readonly SemaphoreSlim _writer = new(1, 1);
    private long _lastRevision = -1;
    private byte[]? _lastBytes;
    private Exception? _unresolvedPublication;

    internal bool IsPublicationUncertain => Volatile.Read(ref _unresolvedPublication) is not null;

    public async Task<DeletionRegister> ReadValidatedAsync(CancellationToken cancellationToken)
    {
        await _writer.WaitAsync(cancellationToken);
        try
        {
            return ReadCurrent().Register;
        }
        finally
        {
            _writer.Release();
        }
    }

    public async Task<DeletionRegisterUpdate> UpdateAsync(
        long expectedRevision,
        DeletionRegister next,
        CancellationToken cancellationToken)
    {
        await _writer.WaitAsync(cancellationToken);
        try
        {
            if (_unresolvedPublication is not null)
            {
                return DeletionRegisterUpdate.Uncertain;
            }

            var (current, predecessor) = ReadCurrent();
            if (expectedRevision != current.Revision)
            {
                return DeletionRegisterUpdate.StaleRevision;
            }

            ValidateLineage(next);
            RecoveryJson.Require(next.Revision == checked(current.Revision + 1));
            byte[] successor = DeletionRegisterJson.Write(next);
            Dictionary<Guid, DeletionRegisterEntry> entries = next.Entries.ToDictionary(entry => entry.AccountUuid);
            foreach (DeletionRegisterEntry entry in current.Entries)
            {
                RecoveryJson.Require(entries.TryGetValue(entry.AccountUuid, out DeletionRegisterEntry? candidate) &&
                    candidate.CommittedAtUtc == entry.CommittedAtUtc);
            }

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                files.Replace(path, successor);
            }
            catch (DurablePublicationException exception)
            {
                if (exception.ReplacementStarted)
                {
                    Volatile.Write(ref _unresolvedPublication, exception);
                }

                Exception? verificationError = InspectPublication(predecessor,
                    exception.ReplacementStarted ? successor : null);
                if (!exception.ReplacementStarted && verificationError is null)
                {
                    return DeletionRegisterUpdate.FailedBeforeCommit;
                }

                // A pathname can expose the new bytes even when the rename is not durable.
                Volatile.Write(ref _unresolvedPublication, verificationError is null
                    ? exception
                    : new AggregateException(exception, verificationError));
                return DeletionRegisterUpdate.Uncertain;
            }

            _lastRevision = next.Revision;
            _lastBytes = successor;
            return DeletionRegisterUpdate.Committed;
        }
        finally
        {
            _writer.Release();
        }
    }

    private (DeletionRegister Register, byte[] Bytes) ReadCurrent()
    {
        if (_unresolvedPublication is not null)
        {
            throw new IOException("Account recovery publication requires offline verification.", _unresolvedPublication);
        }

        var (register, bytes) = ReadCanonical();
        RecoveryJson.Require(_lastRevision < 0 ||
            (register.Revision == _lastRevision && bytes.AsSpan().SequenceEqual(_lastBytes)));
        _lastRevision = register.Revision;
        _lastBytes = bytes;
        return (register, bytes);
    }

    private Exception? InspectPublication(byte[] predecessor, byte[]? successor)
    {
        try
        {
            var (_, bytes) = ReadCanonical();
            RecoveryJson.Require(bytes.AsSpan().SequenceEqual(predecessor) ||
                (successor is not null && bytes.AsSpan().SequenceEqual(successor)));
            return null;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return exception;
        }
    }

    private (DeletionRegister Register, byte[] Bytes) ReadCanonical()
    {
        byte[] bytes = DurableFiles.ReadPrivateFile(path);
        DeletionRegister register = DeletionRegisterJson.Read(bytes);
        ValidateLineage(register);
        return (register, bytes);
    }

    private void ValidateLineage(DeletionRegister register) =>
        RecoveryJson.Require(register.LineageUuid == lineageUuid && register.PhotoRootUuid == photoRootUuid);

    public void Dispose() => _writer.Dispose();
}

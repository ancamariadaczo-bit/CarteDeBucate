public interface IAccountDeletionRegister
{
    Task<VersionedDeletionRecord?> ReadAsync(
        Guid accountUuid, CancellationToken cancellationToken = default);

    Task<DeletionWriteResult> PutAsync(
        AccountDeletionRecord record, string? expectedVersion, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<VersionedDeletionRecord>> ReadAllAsync(
        CancellationToken cancellationToken = default);
}

public sealed record AccountDeletionRecord(
    int SchemaVersion,
    string EnvironmentId,
    Guid LineageId,
    Guid AccountUuid,
    Guid OperationId,
    AccountDeletionState State,
    DateTimeOffset PreparedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<string> PhotoKeys);

public sealed record VersionedDeletionRecord(AccountDeletionRecord Record, string Version);

public enum AccountDeletionState
{
    Prepared,
    Cancelled,
    Committed,
    Completed
}

public enum DeletionWriteResult
{
    Applied,
    Conflict,
    Unknown
}

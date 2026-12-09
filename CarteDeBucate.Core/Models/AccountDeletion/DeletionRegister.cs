using System.Collections.Immutable;

public sealed record DeletionRegister(
    Guid LineageUuid,
    Guid PhotoRootUuid,
    long Revision,
    ImmutableArray<DeletionRegisterEntry> Entries);

public sealed record DeletionRegisterEntry(
    Guid AccountUuid,
    DeletionState State,
    DateTime CommittedAtUtc,
    DateTime? CompletedAtUtc,
    ImmutableArray<string> PendingPhotoKeys);

public enum DeletionState
{
    Pending,
    Complete
}

public enum DeletionRegisterUpdate
{
    Committed,
    FailedBeforeCommit,
    Uncertain,
    StaleRevision
}

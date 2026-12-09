public interface IDeletionRegister
{
    Task<DeletionRegister> ReadValidatedAsync(CancellationToken cancellationToken);

    Task<DeletionRegisterUpdate> UpdateAsync(
        long expectedRevision,
        DeletionRegister next,
        CancellationToken cancellationToken);
}

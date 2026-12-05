public sealed record UserPasswordUpdate(
    int UserId,
    string ExpectedPasswordHash,
    string ExpectedPasswordSalt,
    string ReplacementPasswordHash,
    string ReplacementPasswordSalt);

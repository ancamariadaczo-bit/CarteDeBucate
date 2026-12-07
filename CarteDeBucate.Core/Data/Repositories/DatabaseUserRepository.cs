using Microsoft.Data.Sqlite;
using System.Globalization;

public class DatabaseUserRepository : IUserRepository
{
    private readonly string _connectionString;

    public DatabaseUserRepository(string databasePath)
    {
        _connectionString = SqliteConnectionStringFactory.Create(databasePath);
    }

    public void Add(User user)
    {
        user.Email = EmailNormalizer.Normalize(user.Email);

        Guid accountUuid = Guid.NewGuid();

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Users (
                Email,
                PasswordHash,
                PasswordSalt,
                CreatedAt,
                EmailVerifiedAtUtc,
                PreferredCulture,
                AccountUuid)
            VALUES ($email, $hash, $salt, $createdAt, $emailVerifiedAtUtc, $preferredCulture, $accountUuid);

            SELECT last_insert_rowid();
        """;

        command.Parameters.AddWithValue("$email", user.Email);
        command.Parameters.AddWithValue("$hash", user.PasswordHash);
        command.Parameters.AddWithValue("$salt", user.PasswordSalt);
        command.Parameters.AddWithValue("$createdAt", user.CreatedAt.ToString("O"));
        command.Parameters.AddWithValue(
            "$emailVerifiedAtUtc",
            user.EmailVerifiedAtUtc?.ToUniversalTime().ToString("O") ?? (object)DBNull.Value);
        command.Parameters.AddWithValue(
            "$preferredCulture",
            user.PreferredCulture ?? (object)DBNull.Value);

        command.Parameters.AddWithValue("$accountUuid", accountUuid.ToString("D"));

        long userId = (long)(command.ExecuteScalar() ?? 0);
        user.Id = (int)userId;
        user.AccountUuid = accountUuid;
    }

    public User? GetByEmail(string email)
    {
        string normalizedEmail = EmailNormalizer.Normalize(email);

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Email, PasswordHash, PasswordSalt, CreatedAt, EmailVerifiedAtUtc, PreferredCulture,
                   SecurityVersion, AccountUuid
            FROM Users
            WHERE Email COLLATE NOCASE = $email;
        """;

        command.Parameters.AddWithValue("$email", normalizedEmail);

        using var reader = command.ExecuteReader();

        return ReadUser(reader);
    }

    public User? GetById(int userId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Email, PasswordHash, PasswordSalt, CreatedAt, EmailVerifiedAtUtc, PreferredCulture,
                   SecurityVersion, AccountUuid
            FROM Users
            WHERE Id = $userId;
        """;
        command.Parameters.AddWithValue("$userId", userId);

        using var reader = command.ExecuteReader();

        return ReadUser(reader);
    }

    public long? GetSecurityVersion(int userId, Guid accountUuid)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT SecurityVersion
            FROM Users
            WHERE Id = $userId AND AccountUuid = $accountUuid;
        """;
        command.Parameters.AddWithValue("$userId", userId);
        command.Parameters.AddWithValue("$accountUuid", accountUuid.ToString("D"));

        object? result = command.ExecuteScalar();

        return result is null ? null : (long)result;
    }

    public bool IncrementSecurityVersion(int userId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Users
            SET SecurityVersion = SecurityVersion + 1
            WHERE Id = $userId;
        """;
        command.Parameters.AddWithValue("$userId", userId);

        return command.ExecuteNonQuery() == 1;
    }

    public bool UpdatePassword(UserPasswordUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var transaction = connection.BeginTransaction();

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE Users
            SET PasswordHash = $passwordHash,
                PasswordSalt = $passwordSalt
            WHERE Id = $userId
              AND PasswordHash = $expectedPasswordHash
              AND PasswordSalt = $expectedPasswordSalt;
        """;
        command.Parameters.AddWithValue("$userId", update.UserId);
        command.Parameters.AddWithValue("$expectedPasswordHash", update.ExpectedPasswordHash);
        command.Parameters.AddWithValue("$expectedPasswordSalt", update.ExpectedPasswordSalt);
        command.Parameters.AddWithValue("$passwordHash", update.ReplacementPasswordHash);
        command.Parameters.AddWithValue("$passwordSalt", update.ReplacementPasswordSalt);

        if (command.ExecuteNonQuery() != 1)
        {
            transaction.Rollback();
            return false;
        }

        using var revokeCommand = connection.CreateCommand();
        revokeCommand.Transaction = transaction;
        revokeCommand.CommandText = """
            UPDATE UserEmailTokens
            SET RevokedAtUtc = $revokedAtUtc
            WHERE UserId = $userId
              AND Purpose = $purpose
              AND UsedAtUtc IS NULL
              AND RevokedAtUtc IS NULL;
        """;
        revokeCommand.Parameters.AddWithValue("$revokedAtUtc", DateTime.UtcNow.ToString("O"));
        revokeCommand.Parameters.AddWithValue("$userId", update.UserId);
        revokeCommand.Parameters.AddWithValue("$purpose", (int)EmailTokenPurpose.PasswordReset);
        revokeCommand.ExecuteNonQuery();

        transaction.Commit();
        return true;
    }

    public bool UpdatePreferredCulture(int userId, string preferredCulture)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Users
            SET PreferredCulture = $preferredCulture
            WHERE Id = $userId;
        """;
        command.Parameters.AddWithValue("$preferredCulture", preferredCulture);
        command.Parameters.AddWithValue("$userId", userId);

        return command.ExecuteNonQuery() == 1;
    }

    private static User? ReadUser(SqliteDataReader reader)
    {
        if (!reader.Read())
        {
            return null;
        }

        return new User
        {
            Id = reader.GetInt32(0),
            Email = EmailNormalizer.Normalize(reader.GetString(1)),
            PasswordHash = reader.GetString(2),
            PasswordSalt = reader.GetString(3),
            CreatedAt = DateTime.Parse(reader.GetString(4), null, DateTimeStyles.RoundtripKind),
            EmailVerifiedAtUtc = reader.IsDBNull(5)
                ? null
                : DateTime.Parse(reader.GetString(5), null, DateTimeStyles.RoundtripKind),
            PreferredCulture = reader.IsDBNull(6) ? null : reader.GetString(6),
            SecurityVersion = reader.GetInt64(7),
            AccountUuid = Guid.ParseExact(reader.GetString(8), "D")
        };
    }
}

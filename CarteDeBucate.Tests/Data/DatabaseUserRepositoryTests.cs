using Microsoft.Data.Sqlite;

public class DatabaseUserRepositoryTests
{
    [Fact]
    public void GetByEmail_WithDifferentCasing_ShouldReturnUser()
    {
        WithRepository(repository =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);

            User? result = repository.GetByEmail("AnCa@Example.com");

            Assert.NotNull(result);
            Assert.Equal(user.Id, result.Id);
            Assert.Equal("anca@example.com", result.Email);
            Assert.Equal(user.EmailVerifiedAtUtc, result.EmailVerifiedAtUtc);
            Assert.Equal(user.PreferredCulture, result.PreferredCulture);
            Assert.Equal(1L, result.SecurityVersion);
        });
    }

    [Fact]
    public void Add_WhenEmailDiffersOnlyByCasing_ShouldThrow()
    {
        WithRepository(repository =>
        {
            repository.Add(CreateUser("anca@example.com"));

            Assert.Throws<SqliteException>(() => repository.Add(CreateUser("AnCa@example.com")));
        });
    }

    [Fact]
    public void Login_WithDifferentEmailCasing_ShouldSucceed()
    {
        WithRepository(repository =>
        {
            CurrentUserContext currentUserContext = new CurrentUserContext();
            AuthenticationService authenticationService =
                new AuthenticationService(repository, currentUserContext);
            PasswordHasher passwordHasher = new PasswordHasher();
            (string hash, string salt) = passwordHasher.HashPassword("secret-password");
            repository.Add(new User
            {
                Email = "anca@example.com",
                PasswordHash = hash,
                PasswordSalt = salt,
                CreatedAt = DateTime.UtcNow,
                EmailVerifiedAtUtc = DateTime.UtcNow
            });

            AuthenticationResult result =
                authenticationService.Login("AnCa@Example.com", "secret-password");

            Assert.True(result.IsSuccess);
            Assert.Equal("anca@example.com", result.User?.Email);
            Assert.Equal("anca@example.com", currentUserContext.Email);
        });
    }

    [Fact]
    public void GetById_ShouldReturnUser()
    {
        WithRepository(repository =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);

            User? result = repository.GetById(user.Id);

            Assert.NotNull(result);
            Assert.Equal(user.Email, result.Email);
            Assert.Equal(1L, result.SecurityVersion);
        });
    }

    [Fact]
    public void GetByEmailAndId_ShouldReturnStoredSecurityVersion()
    {
        WithRepository((repository, databasePath) =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);
            SetSecurityVersion(databasePath, user.Id, 5);

            Assert.Equal(5L, repository.GetByEmail(user.Email)?.SecurityVersion);
            Assert.Equal(5L, repository.GetById(user.Id)?.SecurityVersion);
        });
    }

    [Fact]
    public void Users_WhenSqlWritesViolateAccountUuidConstraints_ShouldRejectThem()
    {
        WithRepository((repository, databasePath) =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);

            using SqliteConnection connection =
                new(SqliteConnectionStringFactory.Create(databasePath));
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "UPDATE Users SET AccountUuid = $uuid WHERE Id = $userId;";
            command.Parameters.AddWithValue("$userId", user.Id);
            command.Parameters.AddWithValue("$uuid", Guid.NewGuid().ToString("D"));
            Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());

            command.CommandText = """
                INSERT INTO Users (Email, PasswordHash, PasswordSalt, CreatedAt)
                VALUES ('maria@example.com', 'hash', 'salt', '2026-01-01');
                """;
            Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());

            command.CommandText = """
                INSERT INTO Users (Email, PasswordHash, PasswordSalt, CreatedAt, AccountUuid)
                VALUES ('maria@example.com', 'hash', 'salt', '2026-01-01', $uuid);
                """;
            command.Parameters["$uuid"].Value = user.AccountUuid.ToString("D");
            Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());

            command.Parameters["$uuid"].Value = $"{Guid.NewGuid():D}\0suffix";
            Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
            Assert.Equal(user.AccountUuid, repository.GetById(user.Id)?.AccountUuid);
        });
    }

    [Fact]
    public void GetSecurityVersion_ShouldReturnStoredVersionOrNullWhenTheUserDoesNotExist()
    {
        WithRepository((repository, databasePath) =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);
            SetSecurityVersion(databasePath, user.Id, 5);

            Assert.Equal(5L, repository.GetSecurityVersion(user.Id, user.AccountUuid));
            Assert.Null(repository.GetSecurityVersion(user.Id + 1, user.AccountUuid));
        });
    }

    [Fact]
    public void IncrementSecurityVersion_ShouldPersistOneAtomicIncrementAndReportMissingUsers()
    {
        WithRepository(repository =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);

            Assert.True(repository.IncrementSecurityVersion(user.Id));
            Assert.Equal(2L, repository.GetSecurityVersion(user.Id, user.AccountUuid));
            Assert.False(repository.IncrementSecurityVersion(user.Id + 1));
        });
    }

    [Fact]
    public async Task IncrementSecurityVersion_WhenTwoCallsCompete_ShouldPersistBothIncrements()
    {
        await WithRepositoryAsync(async (repository, databasePath) =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);
            DatabaseUserRepository competingRepository = new DatabaseUserRepository(databasePath);

            Task<bool> firstIncrement = Task.Run(() =>
                repository.IncrementSecurityVersion(user.Id));
            Task<bool> competingIncrement = Task.Run(() =>
                competingRepository.IncrementSecurityVersion(user.Id));

            bool[] results = await Task.WhenAll(firstIncrement, competingIncrement);

            Assert.All(results, result => Assert.True(result));
            Assert.Equal(3L, repository.GetSecurityVersion(user.Id, user.AccountUuid));
        });
    }

    [Fact]
    public void UpdatePassword_WithMatchingCredentials_ShouldReplaceTheHashAndSalt()
    {
        WithRepository(repository =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);
            UserPasswordUpdate update = new(
                user.Id,
                user.PasswordHash,
                user.PasswordSalt,
                "replacement-hash",
                "replacement-salt");

            bool wasUpdated = repository.UpdatePassword(update);
            User? persistedUser = repository.GetById(user.Id);

            Assert.True(wasUpdated);
            Assert.Equal("replacement-hash", persistedUser?.PasswordHash);
            Assert.Equal("replacement-salt", persistedUser?.PasswordSalt);
        });
    }

    [Fact]
    public void UpdatePassword_WhenUserDoesNotExist_ShouldReturnFalse()
    {
        WithRepository(repository =>
        {
            bool wasUpdated = repository.UpdatePassword(new UserPasswordUpdate(
                999,
                "expected-hash",
                "expected-salt",
                "replacement-hash",
                "replacement-salt"));

            Assert.False(wasUpdated);
        });
    }

    [Fact]
    public void UpdatePassword_WhenExpectedCredentialsAreStale_ShouldNotReplaceCredentials()
    {
        WithRepository(repository =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);

            bool wasUpdated = repository.UpdatePassword(new UserPasswordUpdate(
                user.Id,
                "stale-hash",
                user.PasswordSalt,
                "replacement-hash",
                "replacement-salt"));
            User? persistedUser = repository.GetById(user.Id);

            Assert.False(wasUpdated);
            Assert.Equal("hash", persistedUser?.PasswordHash);
            Assert.Equal("salt", persistedUser?.PasswordSalt);
        });
    }

    [Fact]
    public void UpdatePassword_ShouldNotModifyAnotherUser()
    {
        WithRepository(repository =>
        {
            User target = CreateUser("anca@example.com");
            User otherUser = CreateUser("maria@example.com");
            repository.Add(target);
            repository.Add(otherUser);

            bool wasUpdated = repository.UpdatePassword(new UserPasswordUpdate(
                target.Id,
                target.PasswordHash,
                target.PasswordSalt,
                "replacement-hash",
                "replacement-salt"));
            User? persistedOtherUser = repository.GetById(otherUser.Id);

            Assert.True(wasUpdated);
            Assert.Equal("hash", persistedOtherUser?.PasswordHash);
            Assert.Equal("salt", persistedOtherUser?.PasswordSalt);
        });
    }

    [Fact]
    public void UpdatePassword_WhenSqliteThrows_ShouldPropagateTheException()
    {
        string directoryPath = Path.Combine(
            Path.GetTempPath(),
            $"users-directory-{Guid.NewGuid()}");
        Directory.CreateDirectory(directoryPath);

        try
        {
            DatabaseUserRepository repository = new DatabaseUserRepository(directoryPath);

            Assert.Throws<SqliteException>(() => repository.UpdatePassword(
                new UserPasswordUpdate(1, "hash", "salt", "new-hash", "new-salt")));
        }
        finally
        {
            Directory.Delete(directoryPath);
        }
    }

    [Fact]
    public async Task UpdatePassword_WhenTwoRequestsUseTheSameCredentials_ShouldAllowOnlyOneWinner()
    {
        await WithRepositoryAsync(async (repository, databasePath) =>
        {
            PasswordHasher hasher = new();
            (string oldHash, string oldSalt) = hasher.HashPassword("old-password");
            (string firstHash, string firstSalt) = hasher.HashPassword("first-password");
            (string secondHash, string secondSalt) = hasher.HashPassword("second-password");
            User user = CreateUser("anca@example.com");
            user.PasswordHash = oldHash;
            user.PasswordSalt = oldSalt;
            repository.Add(user);
            DatabaseUserRepository competingRepository = new DatabaseUserRepository(databasePath);

            Task<bool> firstUpdate = Task.Run(() => repository.UpdatePassword(
                new UserPasswordUpdate(
                    user.Id,
                    oldHash,
                    oldSalt,
                    firstHash,
                    firstSalt)));
            Task<bool> secondUpdate = Task.Run(() => competingRepository.UpdatePassword(
                new UserPasswordUpdate(
                    user.Id,
                    oldHash,
                    oldSalt,
                    secondHash,
                    secondSalt)));

            bool[] results = await Task.WhenAll(firstUpdate, secondUpdate);
            User persistedUser = Assert.IsType<User>(repository.GetById(user.Id));
            string winningPassword = results[0] ? "first-password" : "second-password";
            string losingPassword = results[0] ? "second-password" : "first-password";

            Assert.Equal(1, results.Count(result => result));
            Assert.True(hasher.VerifyPassword(
                winningPassword,
                persistedUser.PasswordHash,
                persistedUser.PasswordSalt));
            Assert.False(hasher.VerifyPassword(
                losingPassword,
                persistedUser.PasswordHash,
                persistedUser.PasswordSalt));
        });
    }

    [Fact]
    public void UpdatePreferredCulture_ShouldPersistTheSupportedCulture()
    {
        WithRepository(repository =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);

            bool wasUpdated = repository.UpdatePreferredCulture(user.Id, "en-US");

            Assert.True(wasUpdated);
            Assert.Equal("en-US", repository.GetById(user.Id)?.PreferredCulture);
        });
    }

    [Fact]
    public void UpdatePassword_WhenItSucceeds_ShouldRevokeOnlyOpenPasswordResetLinks()
    {
        WithRepository((repository, databasePath) =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);
            InsertActiveToken(databasePath, user.Id, EmailTokenPurpose.PasswordReset, 1);
            InsertActiveToken(databasePath, user.Id, EmailTokenPurpose.EmailChangeVerification, 2);

            bool wasUpdated = repository.UpdatePassword(new UserPasswordUpdate(
                user.Id,
                user.PasswordHash,
                user.PasswordSalt,
                "replacement-hash",
                "replacement-salt"));

            Assert.True(wasUpdated);
            Assert.True(IsTokenRevoked(databasePath, 1));
            Assert.False(IsTokenRevoked(databasePath, 2));
        });
    }

    [Fact]
    public void UpdatePassword_WhenItFails_ShouldKeepOpenPasswordResetLinks()
    {
        WithRepository((repository, databasePath) =>
        {
            User user = CreateUser("anca@example.com");
            repository.Add(user);
            InsertActiveToken(databasePath, user.Id, EmailTokenPurpose.PasswordReset, 1);

            bool wasUpdated = repository.UpdatePassword(new UserPasswordUpdate(
                user.Id,
                "stale-hash",
                user.PasswordSalt,
                "replacement-hash",
                "replacement-salt"));

            Assert.False(wasUpdated);
            Assert.False(IsTokenRevoked(databasePath, 1));
        });
    }

    private static User CreateUser(string email)
    {
        return new User
        {
            Email = email,
            PasswordHash = "hash",
            PasswordSalt = "salt",
            CreatedAt = DateTime.UtcNow,
            EmailVerifiedAtUtc = DateTime.UtcNow,
            PreferredCulture = "ro-RO"
        };
    }

    private static void WithRepository(Action<DatabaseUserRepository> test)
    {
        WithRepository((repository, _) => test(repository));
    }

    private static void WithRepository(Action<DatabaseUserRepository, string> test)
    {
        string databasePath = Path.Combine(
            Path.GetTempPath(),
            $"users-{Guid.NewGuid()}.db");

        try
        {
            AppServiceFactory.EnsureDatabaseIsUpToDate(databasePath);

            DatabaseUserRepository repository = new DatabaseUserRepository(databasePath);
            test(repository, databasePath);
        }
        finally
        {
            if (File.Exists(databasePath))
            {
                File.Delete(databasePath);
            }
        }
    }

    private static async Task WithRepositoryAsync(
        Func<DatabaseUserRepository, string, Task> test)
    {
        string databasePath = Path.Combine(
            Path.GetTempPath(),
            $"users-{Guid.NewGuid()}.db");

        try
        {
            AppServiceFactory.EnsureDatabaseIsUpToDate(databasePath);

            DatabaseUserRepository repository = new DatabaseUserRepository(databasePath);
            await test(repository, databasePath);
        }
        finally
        {
            if (File.Exists(databasePath))
            {
                File.Delete(databasePath);
            }
        }
    }

    private static void InsertActiveToken(
        string databasePath,
        int userId,
        EmailTokenPurpose purpose,
        byte marker)
    {
        byte[] tokenHash = new byte[32];
        tokenHash[0] = marker;
        DateTime now = DateTime.UtcNow;

        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO UserEmailTokens (
                UserId, Purpose, TokenHash, TargetEmail, Culture, CreatedAtUtc, ExpiresAtUtc)
            VALUES (@UserId, @Purpose, @TokenHash, 'anca@example.com', 'ro-RO', @CreatedAtUtc, @ExpiresAtUtc);
            """;
        command.Parameters.AddWithValue("@UserId", userId);
        command.Parameters.AddWithValue("@Purpose", (int)purpose);
        command.Parameters.AddWithValue("@TokenHash", tokenHash);
        command.Parameters.AddWithValue("@CreatedAtUtc", now.ToString("O"));
        command.Parameters.AddWithValue("@ExpiresAtUtc", now.AddHours(1).ToString("O"));
        command.ExecuteNonQuery();
    }

    private static bool IsTokenRevoked(string databasePath, byte marker)
    {
        byte[] tokenHash = new byte[32];
        tokenHash[0] = marker;

        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT RevokedAtUtc FROM UserEmailTokens WHERE TokenHash = @TokenHash;";
        command.Parameters.AddWithValue("@TokenHash", tokenHash);
        return command.ExecuteScalar() is string;
    }

    private static void SetSecurityVersion(string databasePath, int userId, long securityVersion)
    {
        using SqliteConnection connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Users
            SET SecurityVersion = @SecurityVersion
            WHERE Id = @UserId;
            """;
        command.Parameters.AddWithValue("@SecurityVersion", securityVersion);
        command.Parameters.AddWithValue("@UserId", userId);
        command.ExecuteNonQuery();
    }
}

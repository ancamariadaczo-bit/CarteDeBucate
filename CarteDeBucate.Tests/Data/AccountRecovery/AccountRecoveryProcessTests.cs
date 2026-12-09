using System.Diagnostics;
using System.Globalization;

[Collection(nameof(AccountRecoverySubprocessCollection))]
public sealed class AccountRecoveryProcessTests
{
    private const string ProbeDirectory = "CDB_TEST_RECOVERY_PROBE_DIRECTORY";
    private const string ProbeBoundary = "CDB_TEST_RECOVERY_PROBE_BOUNDARY";
    private const string CheckpointName = "checkpoint";
    private static readonly Guid NewAccount = Guid.Parse("da12b226-acce-42a4-89c7-74dc29b4b66b");

    [Theory]
    [InlineData("write", false)]
    [InlineData("flush", false)]
    [InlineData("rename", false)]
    [InlineData("after rename", true)]
    [InlineData("after directory sync", true)]
    public async Task Publication_WhenProcessIsKilled_ShouldRecoverTheCanonicalDecisions(
        string boundary, bool replacementVisible)
    {
        using AccountRecoveryFixture fixture = new();
        AccountRecoveryStorage storage = fixture.Storage();
        storage.Bootstrap();
        Guid earlier = Guid.NewGuid();
        using (AccountRecoveryDeployment deployment = storage.OpenDeployment())
        {
            DeletionRegister initial = await deployment.Register.ReadValidatedAsync(CancellationToken.None);
            Assert.Equal(DeletionRegisterUpdate.Committed, await deployment.Register.UpdateAsync(
                initial.Revision, DeletionRegisterTests.Append(initial, earlier), CancellationToken.None));
        }

        ProcessStartInfo start = StartInfo(fixture.DirectoryPath);
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(typeof(AccountRecoveryProcessTests).Assembly.Location);
        start.ArgumentList.Add($"/TestCaseFilter:FullyQualifiedName={nameof(AccountRecoveryProcessTests)}.{nameof(RunPublicationProbe)}");
        start.Environment[ProbeDirectory] = fixture.DirectoryPath;
        start.Environment[ProbeBoundary] = boundary;

        using Process child = Process.Start(start)!;
        Task<string> output = child.StandardOutput.ReadToEndAsync();
        Task<string> errors = child.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(45));
        try
        {
            string checkpoint = Path.Combine(fixture.DirectoryPath, CheckpointName);
            while (!File.Exists(checkpoint) && !child.HasExited)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
            }

            if (child.HasExited)
            {
                Assert.Fail($"Publication probe exited early. {await output} {await errors}");
            }

            Assert.ThrowsAny<IOException>(() => storage.OpenDeployment());
            int probePid = int.Parse(await File.ReadAllTextAsync(checkpoint, timeout.Token), CultureInfo.InvariantCulture);
            using Process probe = Process.GetProcessById(probePid);
            probe.Kill();
            await probe.WaitForExitAsync(timeout.Token);
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
            }

            await child.WaitForExitAsync();
        }

        using AccountRecoveryDeployment reopened = storage.OpenDeployment();
        DeletionRegister register = await reopened.Register.ReadValidatedAsync(CancellationToken.None);
        Assert.Contains(register.Entries, entry => entry.AccountUuid == earlier);
        Assert.Equal(replacementVisible, register.Entries.Any(entry => entry.AccountUuid == NewAccount));
        Assert.Equal(replacementVisible ? 2 : 1, register.Revision);
    }

    [Fact]
    public async Task RunPublicationProbe()
    {
        string? directory = Environment.GetEnvironmentVariable(ProbeDirectory);
        string? boundary = Environment.GetEnvironmentVariable(ProbeBoundary);
        if (directory is null || boundary is null)
        {
            return;
        }

        AccountRecoveryStorageTests.PublicationProbe probe = new(boundary, () =>
        {
            string checkpoint = Path.Combine(directory, CheckpointName);
            string staging = checkpoint + ".tmp";
            File.WriteAllText(staging, Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            File.Move(staging, checkpoint);
            Thread.Sleep(Timeout.Infinite);
        });
        AccountRecoveryStorage storage = new(
            Path.Combine(directory, "recipes.db"), Path.Combine(directory, "recipe-photos"), probe);
        using AccountRecoveryDeployment deployment = storage.OpenDeployment();
        DeletionRegister register = await deployment.Register.ReadValidatedAsync(CancellationToken.None);
        await deployment.Register.UpdateAsync(register.Revision,
            DeletionRegisterTests.Append(register, NewAccount), CancellationToken.None);
        Assert.Fail("The child did not reach the interruption boundary.");
    }

    [Fact]
    public async Task Host_WhenAutomaticBootstrapIsEnabledForEmptyStorage_ShouldStart()
    {
        using AccountRecoveryFixture fixture = new();
        ProcessStartInfo start = HostStartInfo(fixture, fixture.PhotoRoot, automaticBootstrap: true);
        using Process child = Process.Start(start)!;
        Task<string> errors = child.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        try
        {
            while (await child.StandardOutput.ReadLineAsync(timeout.Token) is string line)
            {
                if (line.Contains("Now listening", StringComparison.OrdinalIgnoreCase))
                {
                    Assert.True(File.Exists(fixture.DatabasePath));
                    Assert.True(File.Exists(fixture.RegisterPath));
                    Assert.True(File.Exists(fixture.PhotoMarkerPath));
                    Assert.True(File.Exists(fixture.InstallationPath));
                    return;
                }
            }

            Assert.Fail($"The automatically initialized host did not start. {await errors}");
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
                await child.WaitForExitAsync();
            }
        }
    }

    [Theory]
    [InlineData("competing process")]
    [InlineData("missing register")]
    [InlineData("corrupt register")]
    [InlineData("uninitialized database")]
    [InlineData("existing database with automatic bootstrap")]
    [InlineData("missing register with automatic bootstrap")]
    [InlineData("wrong photo root")]
    public async Task Host_WhenRecoveryCannotBeVerified_ShouldExitBeforeListenerAndBackupWorker(string failure)
    {
        using AccountRecoveryFixture fixture = new();
        AccountRecoveryStorage storage = fixture.Storage();
        byte[]? originalDatabase = null;
        if (failure == "existing database with automatic bootstrap")
        {
            AppServiceFactory.EnsureDatabaseIsUpToDate(fixture.DatabasePath);
            originalDatabase = File.ReadAllBytes(fixture.DatabasePath);
        }
        else if (failure != "uninitialized database")
        {
            storage.Bootstrap();
        }

        if (failure is "missing register" or "missing register with automatic bootstrap")
        {
            File.Delete(fixture.RegisterPath);
        }

        if (failure == "corrupt register")
        {
            File.WriteAllText(fixture.RegisterPath, "{}");
        }

        string photoRoot = failure == "wrong photo root" ? fixture.PhotoRoot + "-wrong" : fixture.PhotoRoot;
        if (failure == "wrong photo root")
        {
            Directory.CreateDirectory(photoRoot);
        }

        using AccountRecoveryDeployment? owner = failure == "competing process"
            ? storage.OpenDeployment()
            : null;
        ProcessStartInfo start = HostStartInfo(fixture, photoRoot,
            automaticBootstrap: failure.EndsWith("automatic bootstrap", StringComparison.Ordinal));

        using Process child = Process.Start(start)!;
        Task<string> output = child.StandardOutput.ReadToEndAsync();
        Task<string> errors = child.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        try
        {
            await child.WaitForExitAsync(timeout.Token);
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
                await child.WaitForExitAsync();
            }
        }

        Assert.NotEqual(0, child.ExitCode);
        Assert.DoesNotContain("Now listening", await output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Database backup worker started", await output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("account recovery", await errors, StringComparison.OrdinalIgnoreCase);
        if (failure == "uninitialized database")
        {
            Assert.False(File.Exists(fixture.DatabasePath));
            Assert.False(Directory.Exists(fixture.RecoveryPath));
            Assert.False(Directory.Exists(fixture.PhotoRoot));
        }

        if (originalDatabase is not null)
        {
            Assert.Equal(originalDatabase, File.ReadAllBytes(fixture.DatabasePath));
            Assert.False(Directory.Exists(fixture.RecoveryPath));
            Assert.False(Directory.Exists(fixture.PhotoRoot));
        }

        if (failure == "missing register with automatic bootstrap")
        {
            Assert.False(File.Exists(fixture.RegisterPath));
        }
    }

    private static ProcessStartInfo HostStartInfo(
        AccountRecoveryFixture fixture, string photoRoot, bool automaticBootstrap)
    {
        ProcessStartInfo start = StartInfo(AppContext.BaseDirectory);
        start.ArgumentList.Add(typeof(Program).Assembly.Location);
        start.Environment["DatabasePath"] = fixture.DatabasePath;
        start.Environment["RecipePhotosPath"] = photoRoot;
        start.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        start.Environment["DOTNET_ENVIRONMENT"] = "Development";
        start.Environment["Jwt__Key"] = "account-recovery-test-signing-key-not-used-in-production";
        start.Environment["Application__PublicBaseUrl"] = "https://localhost";
        start.Environment["AccountRecovery__BootstrapEmptyStorage"] = automaticBootstrap ? "true" : "false";
        return start;
    }

    private static ProcessStartInfo StartInfo(string directory) => new("dotnet")
    {
        WorkingDirectory = directory,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false
    };
}

// A fork can briefly inherit a lock held by another test before close-on-exec runs.
[CollectionDefinition(nameof(AccountRecoverySubprocessCollection), DisableParallelization = true)]
public sealed class AccountRecoverySubprocessCollection
{
}

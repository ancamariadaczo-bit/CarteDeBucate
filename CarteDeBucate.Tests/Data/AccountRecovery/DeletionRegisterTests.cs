using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

public sealed class DeletionRegisterTests
{
    private static readonly DateTime CommitTime = new(2026, 12, 8, 10, 20, 0, DateTimeKind.Utc);

    [Fact]
    public void Read_WhenPayloadHasSignificantBytes_ShouldValidateTheOriginalDigest()
    {
        DeletionRegister original = Sample();
        byte[] serialized = DeletionRegisterJson.Write(original);
        using JsonDocument document = JsonDocument.Parse(serialized);
        string payload = document.RootElement.GetProperty("payload").GetRawText();
        string spacedPayload = payload.Insert(1, "\n  ");

        Assert.Throws<InvalidDataException>(() =>
            DeletionRegisterJson.Read(Encoding.UTF8.GetBytes(
                Encoding.UTF8.GetString(serialized).Replace(payload, spacedPayload, StringComparison.Ordinal))));

        DeletionRegister loaded = DeletionRegisterJson.Read(Envelope(spacedPayload));
        Assert.Equal(original.LineageUuid, loaded.LineageUuid);
        Assert.Equal(original.PhotoRootUuid, loaded.PhotoRootUuid);
        Assert.Equal(1, loaded.Revision);
        Assert.Equal(original.Entries[0].AccountUuid, loaded.Entries[0].AccountUuid);
        Assert.Equal(CommitTime, loaded.Entries[0].CommittedAtUtc);
        Assert.Equal(original.Entries[0].PendingPhotoKeys.ToArray(), loaded.Entries[0].PendingPhotoKeys.ToArray());
    }

    [Theory]
    [InlineData("\"formatVersion\":1", "\"formatVersion\":2")]
    [InlineData("\"formatVersion\":1", "\"formatVersion\":1,\"formatVersion\":1")]
    [InlineData("\"formatVersion\":1", "\"FormatVersion\":1")]
    [InlineData("\"formatVersion\":1", "\"formatVersion\":1,\"deploymentId\":\"old\"")]
    [InlineData("\"formatVersion\":1,", "")]
    [InlineData("\"revision\":1", "\"revision\":-1")]
    [InlineData("\"revision\":1", "\"revision\":\"1\"")]
    [InlineData("\"revision\":1", "\"revision\":0")]
    [InlineData("\"revision\":1", "\"revision\":9223372036854775808")]
    [InlineData("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", "AAAAAAAA-AAAA-4AAA-8AAA-AAAAAAAAAAAA")]
    [InlineData("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", "00000000-0000-0000-0000-000000000000")]
    [InlineData("2026-12-08T10:20:00.0000000Z", "2026-12-08T10:20:00.0000000+00:00")]
    [InlineData("2026-12-08T10:20:00.0000000Z", "2026-02-31T10:20:00.0000000Z")]
    [InlineData("\"state\":\"pending\"", "\"state\":\"complete\"")]
    [InlineData("\"state\":\"pending\"", "\"state\":\"Pending\"")]
    [InlineData("\"completedAtUtc\":null", "\"completedAtUtc\":\"2026-12-08T10:20:00.0000000Z\"")]
    [InlineData("aaaaaaaaaaaa4aaa8aaaaaaaaaaaaaaa.webp", "../someone.webp")]
    [InlineData("aaaaaaaaaaaa4aaa8aaaaaaaaaaaaaaa.webp", "photo.webp")]
    [InlineData("\"aaaaaaaaaaaa4aaa8aaaaaaaaaaaaaaa.webp\"", "\"aaaaaaaaaaaa4aaa8aaaaaaaaaaaaaaa.webp\",\"aaaaaaaaaaaa4aaa8aaaaaaaaaaaaaaa.webp\"")]
    public void Read_WhenPayloadIsMalformedWithCorrectDigest_ShouldRejectIt(string before, string after)
    {
        using JsonDocument document = JsonDocument.Parse(DeletionRegisterJson.Write(Sample()));
        string payload = document.RootElement.GetProperty("payload").GetRawText();
        Assert.Contains(before, payload, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() =>
            DeletionRegisterJson.Read(Envelope(payload.Replace(before, after, StringComparison.Ordinal))));
    }

    [Fact]
    public void Read_WhenEnvelopeContainsDuplicateFieldsOrTrailingContent_ShouldRejectIt()
    {
        string envelope = Encoding.UTF8.GetString(DeletionRegisterJson.Write(Sample()));
        Assert.Throws<InvalidDataException>(() => DeletionRegisterJson.Read(Encoding.UTF8.GetBytes(envelope + " {}")));
        Assert.Throws<InvalidDataException>(() => DeletionRegisterJson.Read(
            Encoding.UTF8.GetBytes(envelope.Insert(1, "\"sha256\":\"duplicate\","))));
    }

    [Fact]
    public void Read_WhenAccountsOrKeyOwnershipAreDuplicated_ShouldRejectIt()
    {
        using JsonDocument document = JsonDocument.Parse(DeletionRegisterJson.Write(Sample()));
        JsonElement payload = document.RootElement.GetProperty("payload");
        string entries = payload.GetProperty("entries").GetRawText();
        string entry = payload.GetProperty("entries")[0].GetRawText();
        string other = entry.Replace(Sample().Entries[0].AccountUuid.ToString("D"),
            Guid.NewGuid().ToString("D"), StringComparison.Ordinal);

        Assert.Throws<InvalidDataException>(() => DeletionRegisterJson.Read(Envelope(
            payload.GetRawText().Replace(entries, $"[{entry},{entry}]", StringComparison.Ordinal))));
        Assert.Throws<InvalidDataException>(() => DeletionRegisterJson.Read(Envelope(
            payload.GetRawText().Replace(entries, $"[{entry},{other}]", StringComparison.Ordinal))));
    }

    [Fact]
    public void Write_WhenEntriesAndKeysAreUnsorted_ShouldOrderThemAndReadCompletedEntries()
    {
        DeletionRegister register = Sample();
        DeletionRegisterEntry first = register.Entries[0];
        DeletionRegisterEntry completed = new(
            Guid.Parse("00000000-0000-4000-8000-000000000001"),
            DeletionState.Complete, CommitTime, CommitTime, []);
        string laterKey = $"{Guid.Parse("ffffffff-ffff-4fff-8fff-ffffffffffff"):N}.jpg";
        register = register with
        {
            Revision = 2,
            Entries = [first with { PendingPhotoKeys = [laterKey, first.PendingPhotoKeys[0]] }, completed]
        };

        DeletionRegister actual = DeletionRegisterJson.Read(DeletionRegisterJson.Write(register));

        Assert.Equal(completed.AccountUuid, actual.Entries[0].AccountUuid);
        Assert.Equal(CommitTime, actual.Entries[0].CompletedAtUtc);
        Assert.Empty(actual.Entries[0].PendingPhotoKeys);
        Assert.Equal(new[] { first.PendingPhotoKeys[0], laterKey }, actual.Entries[1].PendingPhotoKeys.ToArray());
    }

    [Fact]
    public async Task UpdateAsync_WhenTwoAccountsRace_ShouldCommitBothAfterRecomputingStaleRevision()
    {
        using AccountRecoveryFixture fixture = new();
        AccountRecoveryStorage storage = fixture.Storage();
        storage.Bootstrap();
        using AccountRecoveryDeployment deployment = storage.OpenDeployment();
        IDeletionRegister register = deployment.Register;
        DeletionRegister initial = await register.ReadValidatedAsync(CancellationToken.None);
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();

        Task<DeletionRegisterUpdate> CommitAsync(Guid accountUuid) => Task.Run(() =>
            register.UpdateAsync(initial.Revision, Append(initial, accountUuid), CancellationToken.None));

        DeletionRegisterUpdate[] results = await Task.WhenAll(CommitAsync(first), CommitAsync(second));
        Assert.Single(results, result => result == DeletionRegisterUpdate.StaleRevision);
        Assert.Single(results, result => result == DeletionRegisterUpdate.Committed);
        DeletionRegister current = await register.ReadValidatedAsync(CancellationToken.None);
        Guid remaining = current.Entries[0].AccountUuid == first ? second : first;

        Assert.Equal(DeletionRegisterUpdate.Committed, await register.UpdateAsync(
            current.Revision, Append(current, remaining), CancellationToken.None));
        DeletionRegister final = await register.ReadValidatedAsync(CancellationToken.None);
        Assert.Equal(2, final.Revision);
        Assert.Equal(new[] { first, second }.Order(), final.Entries.Select(entry => entry.AccountUuid).Order());
    }

    [Fact]
    public async Task UpdateAsync_WhenRevisionOrPriorIdentityChanges_ShouldRejectTheReplacement()
    {
        using AccountRecoveryFixture fixture = new();
        AccountRecoveryStorage storage = fixture.Storage();
        storage.Bootstrap();
        using AccountRecoveryDeployment deployment = storage.OpenDeployment();
        IDeletionRegister register = deployment.Register;
        DeletionRegister current = await register.ReadValidatedAsync(CancellationToken.None);
        DeletionRegister first = Append(current, Guid.NewGuid());
        Assert.Equal(DeletionRegisterUpdate.Committed,
            await register.UpdateAsync(current.Revision, first, CancellationToken.None));

        await Assert.ThrowsAsync<InvalidDataException>(() => register.UpdateAsync(1,
            first with { Revision = 3 }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidDataException>(() => register.UpdateAsync(1,
            first with { Revision = 2, Entries = [] }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidDataException>(() => register.UpdateAsync(1,
            first with { Revision = 2, LineageUuid = Guid.NewGuid() }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidDataException>(() => register.UpdateAsync(1,
            first with { Revision = 2, PhotoRootUuid = Guid.NewGuid() }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidDataException>(() => register.UpdateAsync(1,
            first with { Revision = 2, Entries = [first.Entries[0] with { CommittedAtUtc = CommitTime.AddTicks(1) }] },
            CancellationToken.None));

        Assert.Equal(1, (await register.ReadValidatedAsync(CancellationToken.None)).Revision);
    }

    internal static DeletionRegister Append(DeletionRegister register, Guid accountUuid) => register with
    {
        Revision = register.Revision + 1,
        Entries = register.Entries.Add(new DeletionRegisterEntry(
            accountUuid, DeletionState.Pending, CommitTime, null, ImmutableArray<string>.Empty))
    };


    private static DeletionRegister Sample() => new(
        Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"),
        Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb"),
        1, [new DeletionRegisterEntry(
            Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc"),
            DeletionState.Pending, CommitTime, null, ["aaaaaaaaaaaa4aaa8aaaaaaaaaaaaaaa.webp"])]);

    private static byte[] Envelope(string payload)
    {
        string digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        return Encoding.UTF8.GetBytes($"{{\"payload\":{payload},\"sha256\":\"{digest}\"}}");
    }
}

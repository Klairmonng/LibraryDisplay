using System.Runtime.Versioning;
using System.Text;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Ipc;

namespace LibraryDisplay.Core.Tests.Ipc;

public sealed class PipeNamesTests
{
    private const string Sid = "S-1-5-21-1004336348-1177238915-682003330-512";

    [Fact]
    public void PipeName_Sid_IsPrefixPlusTwelveLowerHex()
    {
        var name = PipeNames.PipeName(Sid);

        Assert.Matches("^LibraryDisplay\\.[0-9a-f]{12}$", name);
        Assert.DoesNotContain("1004336348", name, StringComparison.Ordinal);
        Assert.Equal(@"\\.\pipe\" + name, PipeNames.PipePath(Sid));
    }

    [Fact]
    public void SuffixFor_IsStableAndDiffersPerUser()
    {
        Assert.Equal(PipeNames.SuffixFor(Sid), PipeNames.SuffixFor(Sid));
        Assert.NotEqual(PipeNames.SuffixFor(Sid), PipeNames.SuffixFor("S-1-5-21-1-2-3-1001"));
    }

    [Fact]
    public void SuffixFor_KnownValue_MatchesSha256()
    {
        // SHA-256("S-1-5-18") = 0x29 0x9F … — computed independently.
        var expected = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("S-1-5-18"u8))[..12];

        Assert.Equal(expected, PipeNames.SuffixFor("S-1-5-18"));
    }

    [Fact]
    public void MutexNames_AreSessionLocalAndDistinct()
    {
        Assert.StartsWith(@"Local\LibraryDisplay.Manager.", PipeNames.ManagerMutexName(Sid), StringComparison.Ordinal);
        Assert.NotEqual(PipeNames.ManagerMutexName(Sid), PipeNames.DisplayMutexName(Sid));
    }

    [Fact]
    public void ManagerPipeName_Sid_IsDistinctFromDisplayPipeAndHidesSid()
    {
        var name = PipeNames.ManagerPipeName(Sid);

        Assert.Matches("^LibraryDisplay\\.Manager\\.[0-9a-f]{12}$", name);
        Assert.DoesNotContain("1004336348", name, StringComparison.Ordinal);
        Assert.NotEqual(PipeNames.PipeName(Sid), name);
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void CurrentUserSid_OnWindows_LooksLikeASid()
    {
        Assert.StartsWith("S-1-", PipeNames.CurrentUserSid(), StringComparison.Ordinal);
    }
}

public sealed class IpcCodecTests
{
    [Theory]
    [InlineData(123L, LibraryChange.Added, "{\"type\":\"library-changed\",\"bookId\":123,\"change\":\"added\"}\n")]
    [InlineData(7L, LibraryChange.Updated, "{\"type\":\"library-changed\",\"bookId\":7,\"change\":\"updated\"}\n")]
    [InlineData(9L, LibraryChange.Removed, "{\"type\":\"library-changed\",\"bookId\":9,\"change\":\"removed\"}\n")]
    public void Encode_LibraryChanged_MatchesSpecWireFormat(long id, LibraryChange change, string wire)
    {
        Assert.Equal(wire, Encoding.UTF8.GetString(IpcCodec.Encode(new LibraryChangedMessage(id, change))));
    }

    [Fact]
    public void RoundTrip_GenresChanged_Decoded()
    {
        var line = IpcCodec.Encode(new GenresChangedMessage());

        Assert.Equal("{\"type\":\"genres-changed\"}\n", Encoding.UTF8.GetString(line));
        Assert.Equal(new GenresChangedMessage(), IpcCodec.Decode(line.AsSpan(0, line.Length - 1)));
    }

    [Fact]
    public void RoundTrip_LibraryReloaded_MatchesWireFormat()
    {
        var line = IpcCodec.Encode(new LibraryReloadedMessage());

        Assert.Equal("{\"type\":\"library-reloaded\"}\n", Encoding.UTF8.GetString(line));
        Assert.Equal(new LibraryReloadedMessage(), IpcCodec.Decode(line.AsSpan(0, line.Length - 1)));
    }

    [Fact]
    public void Encode_SettingsChanged_MatchesSpecWireFormat()
    {
        Assert.Equal("{\"type\":\"settings-changed\"}\n", Encoding.UTF8.GetString(IpcCodec.Encode(new SettingsChangedMessage())));
    }

    [Theory]
    [InlineData(ManagerSection.Add, "{\"type\":\"show-section\",\"section\":\"add\"}\n")]
    [InlineData(ManagerSection.Library, "{\"type\":\"show-section\",\"section\":\"library\"}\n")]
    [InlineData(ManagerSection.Import, "{\"type\":\"show-section\",\"section\":\"import\"}\n")]
    [InlineData(ManagerSection.Genres, "{\"type\":\"show-section\",\"section\":\"genres\"}\n")]
    [InlineData(ManagerSection.Settings, "{\"type\":\"show-section\",\"section\":\"settings\"}\n")]
    public void RoundTrip_ShowManagerSection_MatchesWireFormat(ManagerSection section, string wire)
    {
        var message = new ShowManagerSectionMessage(section);
        var line = IpcCodec.Encode(message);

        Assert.Equal(wire, Encoding.UTF8.GetString(line));
        Assert.Equal(message, IpcCodec.Decode(line.AsSpan(0, line.Length - 1)));
    }

    [Fact]
    public void RoundTrip_CloseManager_Decoded()
    {
        var line = IpcCodec.Encode(new CloseManagerMessage());

        Assert.Equal("{\"type\":\"close-manager\"}\n", Encoding.UTF8.GetString(line));
        Assert.Equal(new CloseManagerMessage(), IpcCodec.Decode(line.AsSpan(0, line.Length - 1)));
    }

    [Fact]
    public void RoundTrip_AllMessages()
    {
        IpcMessage[] messages =
        [
            new LibraryChangedMessage(42, LibraryChange.Added),
            new LibraryReloadedMessage(),
            new SettingsChangedMessage(),
            new GenresChangedMessage(),
            new ShowManagerSectionMessage(ManagerSection.Import),
            new ShowManagerSectionMessage(ManagerSection.Settings),
            new CloseManagerMessage(),
        ];

        foreach (var message in messages)
        {
            var bytes = IpcCodec.Encode(message);
            Assert.Equal(message, IpcCodec.Decode(bytes.AsSpan(0, bytes.Length - 1)));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"type\":5}")]
    [InlineData("{\"type\":\"format-disk\"}")]
    [InlineData("{\"type\":\"library-changed\"}")]
    [InlineData("{\"type\":\"library-changed\",\"bookId\":0,\"change\":\"added\"}")]
    [InlineData("{\"type\":\"library-changed\",\"bookId\":-3,\"change\":\"added\"}")]
    [InlineData("{\"type\":\"library-changed\",\"bookId\":\"12\",\"change\":\"added\"}")]
    [InlineData("{\"type\":\"library-changed\",\"bookId\":1.5,\"change\":\"added\"}")]
    [InlineData("{\"type\":\"library-changed\",\"bookId\":3,\"change\":\"deleted\"}")]
    [InlineData("{\"type\":\"show-section\"}")]
    [InlineData("{\"type\":\"show-section\",\"section\":1}")]
    [InlineData("{\"type\":\"show-section\",\"section\":\"about\"}")]
    [InlineData("{\"type\":\"library-changed\",\"bookId\":3,\"change\":\"added\"} trailing")]
    [InlineData("{\"a\":{\"b\":{\"c\":{\"d\":{\"e\":1}}}},\"type\":\"settings-changed\"}")]
    public void Decode_InvalidOrUnknown_ReturnsNull(string line)
    {
        Assert.Null(IpcCodec.Decode(line));
    }

    [Fact]
    public void Decode_ExtraFields_AreIgnored()
    {
        Assert.Equal(new SettingsChangedMessage(), IpcCodec.Decode("{\"type\":\"settings-changed\",\"from\":\"Мениджър\"}"));
    }

    [Fact]
    public void Decode_OverLimit_ReturnsNull()
    {
        var line = "{\"type\":\"settings-changed\",\"pad\":\"" + new string('x', IpcMessage.MaxBytes) + "\"}";

        Assert.Null(IpcCodec.Decode(line));
    }
}

public sealed class IpcFramingTests
{
    private static async Task<List<IpcMessage>> ReadAll(byte[] data, int? chunk = null)
    {
        using var stream = chunk is null ? new MemoryStream(data) : new TrickleStream(data, chunk.Value);
        var messages = new List<IpcMessage>();
        await foreach (var m in IpcFraming.ReadMessagesAsync(stream, TestContext.Current.CancellationToken))
        {
            messages.Add(m);
        }

        return messages;
    }

    [Fact]
    public async Task ReadMessagesAsync_SeveralLines_YieldsEachInOrder()
    {
        var data = IpcCodec.Encode(new LibraryChangedMessage(1, LibraryChange.Added))
            .Concat(IpcCodec.Encode(new SettingsChangedMessage()))
            .Concat(IpcCodec.Encode(new LibraryChangedMessage(2, LibraryChange.Removed)))
            .ToArray();

        var messages = await ReadAll(data);

        Assert.Equal<IpcMessage>(
            [new LibraryChangedMessage(1, LibraryChange.Added), new SettingsChangedMessage(), new LibraryChangedMessage(2, LibraryChange.Removed)],
            messages);
    }

    [Fact]
    public async Task ReadMessagesAsync_SplitAcrossReads_StillParses()
    {
        var data = IpcCodec.Encode(new LibraryChangedMessage(77, LibraryChange.Updated)).Concat(IpcCodec.Encode(new SettingsChangedMessage())).ToArray();

        var messages = await ReadAll(data, chunk: 3);

        Assert.Equal(2, messages.Count);
    }

    [Fact]
    public async Task ReadMessagesAsync_OversizeLine_SkippedAndNextLineRead()
    {
        var huge = Encoding.UTF8.GetBytes("{\"type\":\"settings-changed\",\"x\":\"" + new string('y', 10_000) + "\"}\n");
        var data = huge.Concat(IpcCodec.Encode(new LibraryChangedMessage(5, LibraryChange.Added))).ToArray();

        var messages = await ReadAll(data);

        Assert.Equal<IpcMessage>([new LibraryChangedMessage(5, LibraryChange.Added)], messages);
    }

    [Fact]
    public async Task ReadMessagesAsync_GarbageAndCrLfAndNoFinalNewline_Handled()
    {
        var data = Encoding.UTF8.GetBytes("junk\n\n{\"type\":\"settings-changed\"}\r\n{\"type\":\"library-changed\",\"bookId\":3,\"change\":\"added\"}");

        var messages = await ReadAll(data);

        Assert.Equal<IpcMessage>([new SettingsChangedMessage(), new LibraryChangedMessage(3, LibraryChange.Added)], messages);
    }

    /// <summary>Returns at most <c>chunk</c> bytes per read, like a pipe delivering partial writes.</summary>
    private sealed class TrickleStream(byte[] data, int chunk) : MemoryStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(chunk, buffer.Length)], cancellationToken);
    }
}

public sealed class PipeTransportTests
{
    [Fact]
    public async Task PipeClientAndServer_ShowManagerSection_DeliveredOverPipe()
    {
        var pipeName = $"LibraryDisplay.Test.{Guid.NewGuid():N}";
        var received = new TaskCompletionSource<IpcMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new PipeServer(pipeName, m => received.TrySetResult(m));
        server.Start();
        await server.Listening.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        var sent = await PipeClient.TrySendAsync(
            pipeName,
            new ShowManagerSectionMessage(ManagerSection.Settings),
            TimeSpan.FromSeconds(2),
            TestContext.Current.CancellationToken);

        Assert.True(sent);
        var message = await received.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(new ShowManagerSectionMessage(ManagerSection.Settings), message);
    }

    [Fact]
    public async Task PipeClientAndServer_CloseManager_DeliveredOverPipe()
    {
        var pipeName = $"LibraryDisplay.Test.{Guid.NewGuid():N}";
        var received = new TaskCompletionSource<IpcMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new PipeServer(pipeName, m => received.TrySetResult(m));
        server.Start();
        await server.Listening.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        var sent = await PipeClient.TrySendAsync(
            pipeName,
            new CloseManagerMessage(),
            TimeSpan.FromSeconds(2),
            TestContext.Current.CancellationToken);

        Assert.True(sent);
        var message = await received.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(new CloseManagerMessage(), message);
    }
}

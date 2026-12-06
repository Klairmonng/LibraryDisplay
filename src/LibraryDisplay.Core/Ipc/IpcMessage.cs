using System.Text;
using System.Text.Json;
using LibraryDisplay.Core.Infrastructure;

namespace LibraryDisplay.Core.Ipc;

public enum LibraryChange
{
    Added,
    Updated,
    Removed,
}

/// <summary>A message on the Display pipe (spec §2.4): one UTF-8 JSON object per line, at most 4 KB.</summary>
public abstract record IpcMessage
{
    public const int MaxBytes = 4096;

    /// <summary>The JSON "type" value.</summary>
    public abstract string Type { get; }
}

/// <summary><c>{"type":"library-changed","bookId":123,"change":"added"}</c> — Manager → Display.</summary>
public sealed record LibraryChangedMessage(long BookId, LibraryChange Change) : IpcMessage
{
    public const string TypeName = "library-changed";

    public override string Type => TypeName;
}

/// <summary><c>{"type":"library-reloaded"}</c> — Manager → Display: reload library after bulk import or enrichment.</summary>
public sealed record LibraryReloadedMessage : IpcMessage
{
    public const string TypeName = "library-reloaded";

    public override string Type => TypeName;
}

/// <summary><c>{"type":"settings-changed"}</c> — Manager → Display: re-read settings.json.</summary>
public sealed record SettingsChangedMessage : IpcMessage
{
    public const string TypeName = "settings-changed";

    public override string Type => TypeName;
}

/// <summary><c>{"type":"genres-changed"}</c> — Manager → Display: genres were added, renamed, reordered or deleted.</summary>
public sealed record GenresChangedMessage : IpcMessage
{
    public const string TypeName = "genres-changed";

    public override string Type => TypeName;
}

/// <summary><c>{"type":"show-section","section":"settings"}</c> — Display or second launch → running Manager.</summary>
public sealed record ShowManagerSectionMessage(ManagerSection Section) : IpcMessage
{
    public const string TypeName = "show-section";

    public override string Type => TypeName;
}

/// <summary><c>{"type":"close-manager"}</c> — Display quitting → running Manager: close cleanly.</summary>
public sealed record CloseManagerMessage : IpcMessage
{
    public const string TypeName = "close-manager";

    public override string Type => TypeName;
}

/// <summary>Encoding and strict, schema-checked decoding of pipe messages (spec §8: size-limited, schema-checked).</summary>
public static class IpcCodec
{
    /// <summary>The line to send, including the trailing '\n'.</summary>
    /// <exception cref="ArgumentException">The encoded message would exceed <see cref="IpcMessage.MaxBytes"/>.</exception>
    public static byte[] Encode(IpcMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", message.Type);
            if (message is LibraryChangedMessage changed)
            {
                writer.WriteNumber("bookId", changed.BookId);
                writer.WriteString("change", ChangeName(changed.Change));
            }
            else if (message is ShowManagerSectionMessage show)
            {
                writer.WriteString("section", ManagerSections.WireName(show.Section));
            }

            writer.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        if (buffer.Length > IpcMessage.MaxBytes)
        {
            throw new ArgumentException($"IPC message is {buffer.Length} bytes; the limit is {IpcMessage.MaxBytes}.", nameof(message));
        }

        return buffer.ToArray();
    }

    /// <summary>Parses one line (without the newline). Returns null for anything unknown, malformed or oversize.</summary>
    public static IpcMessage? Decode(ReadOnlySpan<byte> line)
    {
        if (line.IsEmpty || line.Length > IpcMessage.MaxBytes)
        {
            return null;
        }

        try
        {
            // Parse (not ParseValue) so trailing bytes after the object are rejected too.
            using var document = JsonDocument.Parse(line.ToArray(), new JsonDocumentOptions { MaxDepth = 4 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            switch (type.GetString())
            {
                case LibraryChangedMessage.TypeName:
                    if (root.TryGetProperty("bookId", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var bookId) && bookId > 0
                        && root.TryGetProperty("change", out var change) && change.ValueKind == JsonValueKind.String
                        && ParseChange(change.GetString()) is { } parsed)
                    {
                        return new LibraryChangedMessage(bookId, parsed);
                    }

                    return null;
                case LibraryReloadedMessage.TypeName:
                    return new LibraryReloadedMessage();
                case SettingsChangedMessage.TypeName:
                    return new SettingsChangedMessage();
                case GenresChangedMessage.TypeName:
                    return new GenresChangedMessage();
                case ShowManagerSectionMessage.TypeName:
                    if (root.TryGetProperty("section", out var section) && section.ValueKind == JsonValueKind.String
                        && ManagerSections.Parse(section.GetString()) is { } target)
                    {
                        return new ShowManagerSectionMessage(target);
                    }

                    return null;
                case CloseManagerMessage.TypeName:
                    return new CloseManagerMessage();
                default:
                    return null; // unknown types are ignored (forward compatibility)
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static IpcMessage? Decode(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Decode(Encoding.UTF8.GetBytes(line));
    }

    private static string ChangeName(LibraryChange change) => change switch
    {
        LibraryChange.Added => "added",
        LibraryChange.Updated => "updated",
        LibraryChange.Removed => "removed",
        _ => throw new ArgumentOutOfRangeException(nameof(change), change, null),
    };

    private static LibraryChange? ParseChange(string? value) => value switch
    {
        "added" => LibraryChange.Added,
        "updated" => LibraryChange.Updated,
        "removed" => LibraryChange.Removed,
        _ => null,
    };
}

/// <summary>Reads newline-framed messages from a pipe stream with the 4 KB line limit enforced while reading.</summary>
public static class IpcFraming
{
    /// <summary>
    /// Yields decoded messages until the stream ends. Lines longer than the limit are skipped up to their newline
    /// (never buffered whole); undecodable lines are skipped.
    /// </summary>
    public static async IAsyncEnumerable<IpcMessage> ReadMessagesAsync(
        Stream stream,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var line = new byte[IpcMessage.MaxBytes];
        var length = 0;
        var discarding = false;
        var chunk = new byte[1024];

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                if (!discarding && length > 0 && IpcCodec.Decode(line.AsSpan(0, length)) is { } last)
                {
                    yield return last;
                }

                yield break;
            }

            for (var i = 0; i < read; i++)
            {
                var b = chunk[i];
                if (b == (byte)'\n')
                {
                    if (!discarding)
                    {
                        var end = length > 0 && line[length - 1] == (byte)'\r' ? length - 1 : length;
                        if (IpcCodec.Decode(line.AsSpan(0, end)) is { } message)
                        {
                            yield return message;
                        }
                    }

                    length = 0;
                    discarding = false;
                }
                else if (!discarding)
                {
                    if (length == line.Length)
                    {
                        discarding = true; // too long: drop the rest of this line
                        length = 0;
                    }
                    else
                    {
                        line[length++] = b;
                    }
                }
            }
        }
    }
}

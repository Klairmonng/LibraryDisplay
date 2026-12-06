using System.Text.Json;
using System.Text.Json.Serialization;
using LibraryDisplay.Core.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibraryDisplay.Core.Settings;

/// <summary>
/// Reads and writes settings.json. Writes are atomic (temp file + replace) so a crash never leaves a
/// half-written file; a damaged file is renamed to <c>settings.json.bad</c> and defaults are used.
/// </summary>
public sealed partial class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private readonly string _path;
    private readonly ISecretProtector _protector;
    private readonly ILogger _logger;

    public SettingsStore(string path, ISecretProtector protector, ILogger<SettingsStore>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(protector);
        _path = path;
        _protector = protector;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
    }

    public string FilePath => _path;

    /// <summary>Loads the settings; missing file → defaults, damaged file → defaults (file kept as .bad).</summary>
    public AppSettings Load()
    {
        if (!File.Exists(_path))
        {
            return AppSettings.Default;
        }

        try
        {
            var json = File.ReadAllText(_path);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (settings is null)
            {
                throw new JsonException("settings.json is null");
            }

            return settings.Normalized();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException or FormatException)
        {
            var badPath = _path + ".bad";
            LogDamaged(_logger, badPath, ex.GetType().Name);
            File.Move(_path, badPath, overwrite: true);
            return AppSettings.Default;
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(settings.Normalized(), JsonOptions);
        var tempPath = _path + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, _path, overwrite: true);
    }

    /// <summary>The decrypted Google Books key, or null when none is set or it cannot be decrypted.</summary>
    public string? ReadGoogleApiKey(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.GoogleApiKeyProtected is null)
        {
            return null;
        }

        if (_protector.TryUnprotect(settings.GoogleApiKeyProtected, out var key))
        {
            return key;
        }

        LogKeyUnreadable(_logger);
        return null;
    }

    /// <summary>Returns settings with the key encrypted; null or blank removes it.</summary>
    public AppSettings WithGoogleApiKey(AppSettings settings, string? apiKey)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings with
        {
            GoogleApiKeyProtected = string.IsNullOrWhiteSpace(apiKey) ? null : _protector.Protect(apiKey.Trim()),
        };
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        options.Converters.Add(new RgbJsonConverter());
        return options;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "settings.json could not be read ({Error}); using defaults, damaged file kept at {BadPath}")]
    private static partial void LogDamaged(ILogger logger, string badPath, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stored Google Books key could not be decrypted (different user or machine); it must be entered again")]
    private static partial void LogKeyUnreadable(ILogger logger);
}

/// <summary>Writes <see cref="Rgb"/> as "#RRGGBB".</summary>
public sealed class RgbJsonConverter : JsonConverter<Rgb>
{
    public override Rgb Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.GetString();
        return Rgb.TryParseHex(text, out var color) ? color : throw new JsonException($"Not a #RRGGBB colour: '{text}'");
    }

    public override void Write(Utf8JsonWriter writer, Rgb value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToHex());
    }
}

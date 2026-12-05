using LibraryDisplay.Core.Infrastructure;

namespace LibraryDisplay.Core.Tests.Infrastructure;

public sealed class StartupRegistrationTests
{
    private const string Exe = @"C:\Program Files\Library Display\LibraryDisplay.exe";

    [Fact]
    public void Command_ExportedBuild_QuotedExeOnly() =>
        Assert.Equal("\"" + Exe + "\"", StartupRegistration.Command(Exe));

    [Fact]
    public void Command_ProjectWithTrailingBackslash_QuotesWithoutEscapingTheQuote() =>
        Assert.Equal(@"""C:\Godot\godot.exe"" --path ""D:\Библиотека\game""", StartupRegistration.Command(@"C:\Godot\godot.exe", @"D:\Библиотека\game\"));

    [Fact]
    public void Sync_EnabledAndMissing_Added()
    {
        var key = new FakeRunKey();
        Assert.Equal(StartupChange.Added, StartupRegistration.Sync(key, enabled: true, "\"a.exe\""));
        Assert.Equal("\"a.exe\"", key.Values[StartupRegistration.ValueName]);
    }

    [Fact]
    public void Sync_EnabledAndExeMoved_Updated()
    {
        var key = new FakeRunKey { Values = { [StartupRegistration.ValueName] = "\"old.exe\"" } };
        Assert.Equal(StartupChange.Updated, StartupRegistration.Sync(key, enabled: true, "\"new.exe\""));
        Assert.Equal("\"new.exe\"", key.Values[StartupRegistration.ValueName]);
    }

    [Fact]
    public void Sync_EnabledAndSameIgnoringCase_None()
    {
        var key = new FakeRunKey { Values = { [StartupRegistration.ValueName] = @"""C:\A.EXE""" } };
        Assert.Equal(StartupChange.None, StartupRegistration.Sync(key, enabled: true, @"""c:\a.exe"""));
        Assert.Equal(0, key.Writes);
    }

    [Fact]
    public void Sync_DisabledAndPresent_Removed()
    {
        var key = new FakeRunKey { Values = { [StartupRegistration.ValueName] = "\"a.exe\"" } };
        Assert.Equal(StartupChange.Removed, StartupRegistration.Sync(key, enabled: false, "\"a.exe\""));
        Assert.Empty(key.Values);
    }

    [Fact]
    public void Sync_DisabledAndMissing_NoWrite()
    {
        var key = new FakeRunKey();
        Assert.Equal(StartupChange.None, StartupRegistration.Sync(key, enabled: false, "\"a.exe\""));
        Assert.Equal(0, key.Writes);
    }

    private sealed class FakeRunKey : IRunKey
    {
        public Dictionary<string, string> Values { get; } = [];

        public int Writes { get; private set; }

        public string? Read(string name) => Values.GetValueOrDefault(name);

        public void Write(string name, string command)
        {
            Writes++;
            Values[name] = command;
        }

        public void Remove(string name)
        {
            Writes++;
            Values.Remove(name);
        }
    }
}

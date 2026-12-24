using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.History;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

/// <summary>Verlauf mit eigener Datenbank. <see cref="Restart"/> spielt einen Neustart der App nach.</summary>
internal sealed class HistoryFixture : IDisposable
{
    private readonly TempDirectory _temp = new();
    private AppDatabase _database;

    public HistoryFixture()
    {
        MkvTool = new MkvToolService(new SettingsService(_temp.Combine("settings.json")), Runner, TestAccess.Everything);
        (_database, History) = Open();
    }

    public FakeProcessRunner Runner { get; } = new();
    public MkvToolService MkvTool { get; }
    public OperationHistory History { get; private set; }

    public Task<UndoResult> UndoLatestAsync() => History.UndoAsync(History.LatestUndoable!.Id);

    public void Restart()
    {
        _database.Dispose();
        (_database, History) = Open();
    }

    private (AppDatabase, OperationHistory) Open()
    {
        var database = new AppDatabase(_temp.Combine("daten", AppDatabase.FileName));
        var history = new OperationHistory(database, TestAccess.Operations, TestAccess.RecycleBinIn(_temp.Path), MkvTool);
        history.Initialize();
        return (database, history);
    }

    public void Dispose()
    {
        _database.Dispose();
        _temp.Dispose();
    }
}

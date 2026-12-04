using System.Text.Json.Nodes;
using AtomikSocialFlow.Infrastructure.Persistence;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Tests.Persistence;

public sealed class JsonFileStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "asf-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();

    private sealed record Shape(string Name, int Count);

    private string FilePath => Path.Combine(_directory, "data.json");

    private JsonFileStore<Shape> CreateStore(Func<Shape>? defaultFactory = null) =>
        new(FilePath, _clock, NullLogger.Instance, new JsonFileStoreOptions<Shape>
        {
            CurrentSchemaVersion = 1,
            DefaultFactory = defaultFactory ?? (() => new Shape("default", 0)),
        });

    [Fact]
    public async Task LoadAsync_NoFile_ReturnsDefault()
    {
        var store = CreateStore();

        var value = await store.LoadAsync(TestContext.Current.CancellationToken);

        value.ShouldBe(new Shape("default", 0));
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTrips()
    {
        var store = CreateStore();

        await store.SaveAsync(new Shape("Atomik", 42), TestContext.Current.CancellationToken);
        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);

        loaded.ShouldBe(new Shape("Atomik", 42));
    }

    [Fact]
    public async Task SaveAsync_WritesSchemaVersionEnvelope()
    {
        var store = CreateStore();

        await store.SaveAsync(new Shape("Atomik", 42), TestContext.Current.CancellationToken);
        var text = await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken);
        var envelope = JsonNode.Parse(text)!.AsObject();

        envelope["schemaVersion"]!.GetValue<int>().ShouldBe(1);
        envelope["data"]!["name"]!.GetValue<string>().ShouldBe("Atomik");
    }

    [Fact]
    public async Task SaveAsync_LeavesNoTempFilesBehind()
    {
        var store = CreateStore();

        await store.SaveAsync(new Shape("Atomik", 42), TestContext.Current.CancellationToken);

        Directory.GetFiles(_directory).ShouldHaveSingleItem().ShouldBe(FilePath);
    }

    [Fact]
    public async Task SaveAsync_CreatesDirectoryLazily()
    {
        Directory.Exists(_directory).ShouldBeFalse();
        var store = CreateStore();

        await store.SaveAsync(new Shape("Atomik", 1), TestContext.Current.CancellationToken);

        Directory.Exists(_directory).ShouldBeTrue();
    }

    [Fact]
    public async Task LoadAsync_CorruptJson_BacksUpAndReturnsDefault()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ not valid json", TestContext.Current.CancellationToken);
        var store = CreateStore();

        var value = await store.LoadAsync(TestContext.Current.CancellationToken);

        value.ShouldBe(new Shape("default", 0));
        var backupName = $"data.json.bak-{_clock.UtcNow:yyyyMMddHHmmss}";
        File.Exists(Path.Combine(_directory, backupName)).ShouldBeTrue();
    }

    [Fact]
    public async Task LoadAsync_CorruptJson_OriginalContentPreservedInBackup()
    {
        Directory.CreateDirectory(_directory);
        const string original = "{ not valid json";
        await File.WriteAllTextAsync(FilePath, original, TestContext.Current.CancellationToken);
        var store = CreateStore();

        await store.LoadAsync(TestContext.Current.CancellationToken);

        var backupName = $"data.json.bak-{_clock.UtcNow:yyyyMMddHHmmss}";
        var backupContent = await File.ReadAllTextAsync(Path.Combine(_directory, backupName), TestContext.Current.CancellationToken);
        backupContent.ShouldBe(original);
    }

    [Fact]
    public async Task LoadAsync_MissingSchemaVersionField_TreatedAsCorrupt()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, """{ "data": { "name": "x", "count": 1 } }""", TestContext.Current.CancellationToken);
        var store = CreateStore();

        var value = await store.LoadAsync(TestContext.Current.CancellationToken);

        value.ShouldBe(new Shape("default", 0));
    }

    [Fact]
    public async Task LoadAsync_MissingMigrationForOldSchemaVersion_TreatedAsCorrupt()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(
            FilePath, """{ "schemaVersion": 1, "data": { "name": "x", "count": 1 } }""", TestContext.Current.CancellationToken);
        var store = new JsonFileStore<Shape>(FilePath, _clock, NullLogger.Instance, new JsonFileStoreOptions<Shape>
        {
            CurrentSchemaVersion = 2,
            DefaultFactory = () => new Shape("default", 0),
        });

        var value = await store.LoadAsync(TestContext.Current.CancellationToken);

        value.ShouldBe(new Shape("default", 0));
    }

    private sealed record ShapeV1(string Name);
    private sealed record ShapeV2(string Name, string Description);

    private sealed class AddsDefaultDescriptionMigration : IJsonMigration
    {
        public int FromVersion => 1;

        public JsonNode Apply(JsonNode data)
        {
            var obj = data.AsObject();
            obj["description"] ??= "n/a";
            return obj;
        }
    }

    [Fact]
    public async Task LoadAsync_V1FileWithV2Migration_MigratesAndAddsDefaultField()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(
            FilePath, """{ "schemaVersion": 1, "data": { "name": "Atomik" } }""", TestContext.Current.CancellationToken);
        var store = new JsonFileStore<ShapeV2>(FilePath, _clock, NullLogger.Instance, new JsonFileStoreOptions<ShapeV2>
        {
            CurrentSchemaVersion = 2,
            Migrations = [new AddsDefaultDescriptionMigration()],
            DefaultFactory = () => new ShapeV2("default", "n/a"),
        });

        var value = await store.LoadAsync(TestContext.Current.CancellationToken);

        value.ShouldBe(new ShapeV2("Atomik", "n/a"));
    }

    [Fact]
    public async Task SaveAsync_AfterMigratedLoad_WritesCurrentSchemaVersion()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(
            FilePath, """{ "schemaVersion": 1, "data": { "name": "Atomik" } }""", TestContext.Current.CancellationToken);
        var store = new JsonFileStore<ShapeV2>(FilePath, _clock, NullLogger.Instance, new JsonFileStoreOptions<ShapeV2>
        {
            CurrentSchemaVersion = 2,
            Migrations = [new AddsDefaultDescriptionMigration()],
            DefaultFactory = () => new ShapeV2("default", "n/a"),
        });
        var value = await store.LoadAsync(TestContext.Current.CancellationToken);

        await store.SaveAsync(value, TestContext.Current.CancellationToken);

        var text = await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken);
        JsonNode.Parse(text)!["schemaVersion"]!.GetValue<int>().ShouldBe(2);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

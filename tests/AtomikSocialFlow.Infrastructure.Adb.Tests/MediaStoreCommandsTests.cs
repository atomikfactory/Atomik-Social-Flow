namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class MediaStoreCommandsTests
{
    [Fact]
    public void BuildScanFileCommand_RendersContentCallWithScanFileMethod()
    {
        var command = MediaStoreCommands.BuildScanFileCommand("/storage/emulated/0/Movies/AtomikSocialFlow/clip.mp4");

        command.Arguments.ShouldBe([
            "content", "call",
            "--uri", "content://media/external/file",
            "--method", "scan_file",
            "--arg", "/storage/emulated/0/Movies/AtomikSocialFlow/clip.mp4",
        ]);
    }

    [Fact]
    public void BuildQueryCommand_RendersContentQueryWithWhereClause()
    {
        var command = MediaStoreCommands.BuildQueryCommand("Movies/AtomikSocialFlow/", "clip.mp4");

        command.Arguments.ShouldBe([
            "content", "query",
            "--uri", "content://media/external/video/media",
            "--projection", "_id:_display_name:_size",
            "--where", "relative_path='Movies/AtomikSocialFlow/' AND _display_name='clip.mp4'",
        ]);
    }

    [Fact]
    public void ParseRows_TypicalRow_ExtractsIdNameAndSize()
    {
        const string output = "Row: 0 _id=1000028976, _display_name=clip.mp4, _size=5250019\n";

        var rows = MediaStoreCommands.ParseRows(output);

        rows.Count.ShouldBe(1);
        rows[0].Id.ShouldBe("1000028976");
        rows[0].DisplayName.ShouldBe("clip.mp4");
        rows[0].SizeBytes.ShouldBe(5250019L);
    }

    [Fact]
    public void ParseRows_NoRows_ReturnsEmpty()
    {
        MediaStoreCommands.ParseRows("No result found.").ShouldBeEmpty();
    }

    [Fact]
    public void ParseRows_MultipleRows_ExtractsEachInOrder()
    {
        // Gap test (A6): only a single-row fixture was covered before; a stale/duplicate MediaStore
        // entry from a previous run can legitimately return more than one row for the same query.
        const string output =
            "Row: 0 _id=1000028976, _display_name=clip.mp4, _size=5250019\n" +
            "Row: 1 _id=1000028999, _display_name=clip.mp4, _size=5250019\n";

        var rows = MediaStoreCommands.ParseRows(output);

        rows.Count.ShouldBe(2);
        rows[0].Id.ShouldBe("1000028976");
        rows[1].Id.ShouldBe("1000028999");
    }

    [Fact]
    public void ParseRows_WhitespaceOnly_ReturnsEmpty()
    {
        MediaStoreCommands.ParseRows("   \n").ShouldBeEmpty();
    }
}

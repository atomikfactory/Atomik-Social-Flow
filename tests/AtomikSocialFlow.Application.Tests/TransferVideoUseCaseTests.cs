using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Application.Tests;

public sealed class TransferVideoUseCaseTests
{
    private static VideoAsset MakeVideo(string fileName = "My Short (final) & más.mp4") =>
        new("C:\\vids\\" + fileName, fileName, 1_000_000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");

    [Fact]
    public async Task ExecuteAsync_ValidVideo_TransfersWithSanitizedUniqueRemoteName()
    {
        var transferService = new FakeVideoTransferService();
        var useCase = new TransferVideoUseCase(transferService);
        var device = FakeDevice.Pixel();
        var video = MakeVideo();

        var result = await useCase.ExecuteAsync(device, video, progress: null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        transferService.Calls.Count.ShouldBe(1);
        var remoteFileName = transferService.Calls[0].RemoteFileName;
        remoteFileName.ShouldEndWith(".mp4");
        remoteFileName.ShouldAllBe(c => char.IsAsciiLetterOrDigit(c) || c == '.' || c == '_' || c == '-');
        result.Value.RemotePath.ShouldStartWith(TransferVideoUseCase.RemoteDirectory);
    }

    [Fact]
    public async Task ExecuteAsync_TransferFails_ReturnsMappedError()
    {
        var transferService = new FakeVideoTransferService { FailureToReturn = new Error("Adb.DeviceLost", "gone") };
        var useCase = new TransferVideoUseCase(transferService);

        var result = await useCase.ExecuteAsync(FakeDevice.Pixel(), MakeVideo(), progress: null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Device.Lost");
    }

    [Fact]
    public async Task ExecuteAsync_SizeMismatch_ReturnsError()
    {
        var video = MakeVideo();
        var transferService = new StubTransferService(new DeviceVideoReference("/sdcard/Movies/AtomikSocialFlow/x.mp4", "1", null, video.SizeBytes + 1));
        var useCase = new TransferVideoUseCase(transferService);

        var result = await useCase.ExecuteAsync(FakeDevice.Pixel(), video, progress: null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Transfer.SizeMismatch");
    }

    private sealed class StubTransferService(DeviceVideoReference reference) : IVideoTransferService
    {
        public Task<Result<DeviceVideoReference>> TransferAsync(
            DeviceInfo device, VideoAsset video, string remoteFileName, IProgress<TransferProgress>? progress, CancellationToken cancellationToken) =>
            Task.FromResult(Result<DeviceVideoReference>.Success(reference));
    }
}

using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Adb.Parsing;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class TrackDevicesParserTests
{
    [Fact]
    public void TryReadFrame_IncompleteBuffer_ReturnsNullWithoutConsuming()
    {
        var result = TrackDevicesParser.TryReadFrame("00");

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeNull();
    }

    [Fact]
    public void TryReadFrame_IncompleteFramePayload_ReturnsNull()
    {
        // Header claims 0x0010 (16) bytes of payload but only 5 are present.
        var result = TrackDevicesParser.TryReadFrame("0010abcde");

        result.Value.ShouldBeNull();
    }

    [Fact]
    public void TryReadFrame_InvalidHexHeader_ReturnsParseError()
    {
        var result = TrackDevicesParser.TryReadFrame("ZZZZanything");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.ParseError);
    }

    [Fact]
    public void TryReadFrame_ZeroLengthFrame_ReturnsEmptyDeviceListAndConsumesHeaderOnly()
    {
        var result = TrackDevicesParser.TryReadFrame("0000" + "trailing");

        result.IsSuccess.ShouldBeTrue();
        result.Value!.Devices.ShouldBeEmpty();
        result.Value.ConsumedChars.ShouldBe(4);
    }

    [Fact]
    public void TryReadFrame_CompleteFrame_ParsesDevicesAndConsumesExactLength()
    {
        const string body = "ABCDEF01234567 device\n";
        var header = body.Length.ToString("X4", System.Globalization.CultureInfo.InvariantCulture);
        var buffer = header + body + "0000";

        var result = TrackDevicesParser.TryReadFrame(buffer);

        result.IsSuccess.ShouldBeTrue();
        var frame = result.Value!;
        frame.ConsumedChars.ShouldBe(4 + body.Length);
        frame.Devices.Count.ShouldBe(1);
        frame.Devices[0].Serial.ShouldBe("ABCDEF01234567");
        frame.Devices[0].State.ShouldBe(DeviceState.Device);
    }
}

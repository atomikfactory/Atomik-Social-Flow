using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Parsing;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class DeviceListParserTests
{
    [Fact]
    public void Parse_EmptyList_ReturnsNoDevices()
    {
        var devices = DeviceListParser.Parse("List of devices attached\n\n");

        devices.ShouldBeEmpty();
    }

    [Fact]
    public void Parse_TrackDevicesBodyWithTabSeparators_ParsesSerialAndState()
    {
        // `adb track-devices` frames separate serial and state with a TAB, not spaces.
        var devices = DeviceListParser.Parse("ABCDEF01234567\tdevice\nemulator-5562\toffline\n");

        devices.Count.ShouldBe(2);
        devices[0].Serial.ShouldBe("ABCDEF01234567");
        devices[0].State.ShouldBe(DeviceState.Device);
        devices[1].Serial.ShouldBe("emulator-5562");
        devices[1].State.ShouldBe(DeviceState.Offline);
    }

    [Fact]
    public void Parse_SingleAuthorizedDeviceWithFullTokens_ParsesAllFields()
    {
        const string output =
            "List of devices attached\n" +
            "ABCDEF01234567 device usb:1-2 product:husky model:Pixel_8 device:husky transport_id:1\n";

        var devices = DeviceListParser.Parse(output);

        devices.Count.ShouldBe(1);
        var device = devices[0];
        device.Serial.ShouldBe("ABCDEF01234567");
        device.State.ShouldBe(DeviceState.Device);
        device.Product.ShouldBe("husky");
        device.Model.ShouldBe("Pixel_8");
        device.Device.ShouldBe("husky");
        device.TransportId.ShouldBe("1");
    }

    [Fact]
    public void Parse_OfflineEmulatorWithMinimalTokens_ParsesSerialAndState()
    {
        var devices = DeviceListParser.Parse("List of devices attached\r\nemulator-5562  offline transport_id:2\r\n");

        devices.Count.ShouldBe(1);
        devices[0].Serial.ShouldBe("emulator-5562");
        devices[0].State.ShouldBe(DeviceState.Offline);
        devices[0].Model.ShouldBeNull();
    }

    [Fact]
    public void Parse_UnauthorizedDevice_MapsToUnauthorizedState()
    {
        var devices = DeviceListParser.Parse("List of devices attached\n0123456789ABCDEF unauthorized usb:1-3 transport_id:3\n");

        devices[0].State.ShouldBe(DeviceState.Unauthorized);
    }

    [Fact]
    public void Parse_NoPermissionsDevice_MapsToNoPermissionsStateAndKeepsTrailingTokens()
    {
        const string output =
            "List of devices attached\n" +
            "ZY223JKLM no permissions (user is not in the plugdev group); usb:1-4 transport_id:4\n";

        var devices = DeviceListParser.Parse(output);

        devices.Count.ShouldBe(1);
        devices[0].Serial.ShouldBe("ZY223JKLM");
        devices[0].State.ShouldBe(DeviceState.NoPermissions);
        devices[0].TransportId.ShouldBe("4");
    }

    [Fact]
    public void Parse_MultipleDevicesWithDaemonBannerAndCrlf_IgnoresBannerAndParsesBoth()
    {
        const string output =
            "* daemon not running; starting now at tcp:5037\r\n" +
            "* daemon started successfully\r\n" +
            "List of devices attached\r\n" +
            "ABCDEF01234567 device usb:1-2 product:husky model:Pixel_8 device:husky transport_id:1\r\n" +
            "emulator-5562  offline transport_id:2\r\n" +
            "\r\n";

        var devices = DeviceListParser.Parse(output);

        devices.Count.ShouldBe(2);
        devices[0].Serial.ShouldBe("ABCDEF01234567");
        devices[1].Serial.ShouldBe("emulator-5562");
    }

    [Fact]
    public void Parse_UnknownStateWord_MapsToUnknown()
    {
        var devices = DeviceListParser.Parse("List of devices attached\n0123456789ABCDEF bootloader\n");

        devices[0].State.ShouldBe(DeviceState.Unknown);
    }
}

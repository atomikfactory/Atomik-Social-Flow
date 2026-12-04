using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb.Parsing;

/// <summary>Parses the output of <c>adb devices -l</c> (or the equivalent body of a <c>track-devices</c>
/// frame, which omits the header line). Pure and fixture-tested.</summary>
internal static class DeviceListParser
{
    /// <summary>Parses <paramref name="output" /> into the devices it lists. Blank lines, the
    /// "List of devices attached" header, and "* daemon ..." banner lines are ignored. Windows (CRLF)
    /// and Unix (LF) line endings are both accepted.</summary>
    public static IReadOnlyList<AdbDevice> Parse(string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        var devices = new List<AdbDevice>();
        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r').Trim();
            if (line.Length == 0
                || line.Equals("List of devices attached", StringComparison.Ordinal)
                || line.StartsWith('*'))
            {
                continue;
            }

            if (TryParseLine(line) is { } device)
            {
                devices.Add(device);
            }
        }

        return devices;
    }

    // `adb devices -l` separates tokens with spaces, but the `track-devices` stream separates the
    // serial from the state with a single TAB ("ABCDEF01234567\tdevice"); both must parse.
    private static readonly char[] _tokenSeparators = [' ', '\t'];

    private static AdbDevice? TryParseLine(string line)
    {
        var tokens = line.Split(_tokenSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 2)
        {
            return null;
        }

        var serial = tokens[0];
        var rest = tokens.AsSpan(1);

        string stateText;
        int consumed;
        if (rest.Length >= 2 && rest[0] == "no" && rest[1].StartsWith("permissions", StringComparison.Ordinal))
        {
            stateText = "no permissions";
            consumed = 2;
            while (consumed < rest.Length && !rest[consumed].Contains(':', StringComparison.Ordinal))
            {
                consumed++;
            }
        }
        else
        {
            stateText = rest[0];
            consumed = 1;
        }

        string? product = null, model = null, deviceName = null, transportId = null;
        for (var i = consumed; i < rest.Length; i++)
        {
            var token = rest[i];
            var separator = token.IndexOf(':', StringComparison.Ordinal);
            if (separator <= 0)
            {
                continue;
            }

            var key = token[..separator];
            var value = token[(separator + 1)..];
            switch (key)
            {
                case "product":
                    product = value;
                    break;
                case "model":
                    model = value;
                    break;
                case "device":
                    deviceName = value;
                    break;
                case "transport_id":
                    transportId = value;
                    break;
            }
        }

        return new AdbDevice(serial, MapState(stateText), product, model, deviceName, transportId);
    }

    private static DeviceState MapState(string state) => state switch
    {
        "device" => DeviceState.Device,
        "unauthorized" => DeviceState.Unauthorized,
        "offline" => DeviceState.Offline,
        "no permissions" => DeviceState.NoPermissions,
        _ => DeviceState.Unknown,
    };
}

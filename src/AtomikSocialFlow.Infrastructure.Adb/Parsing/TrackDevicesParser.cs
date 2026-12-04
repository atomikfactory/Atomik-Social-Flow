using System.Globalization;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb.Parsing;

/// <summary>Parses the hex length-prefixed frame stream produced by <c>adb track-devices</c>
/// (each frame is a 4-hex-digit byte length followed by that many characters of a device-list body,
/// with no "List of devices attached" header).</summary>
internal static class TrackDevicesParser
{
    /// <summary>One decoded frame: the device list it carried, and how many characters of the input
    /// buffer it consumed.</summary>
    public sealed record Frame(IReadOnlyList<AdbDevice> Devices, int ConsumedChars);

    /// <summary>
    /// Attempts to read a single complete frame from the start of <paramref name="buffer" />.
    /// Returns a successful result carrying <c>null</c> when the buffer holds an incomplete frame
    /// (the caller should append more input and retry), or <see cref="AdbErrorCodes.ParseError" /> when
    /// the length header is not valid hexadecimal.
    /// </summary>
    public static Result<Frame?> TryReadFrame(string buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        if (buffer.Length < 4)
        {
            return Result<Frame?>.Success(null);
        }

        if (!int.TryParse(buffer.AsSpan(0, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var length))
        {
            return new Error(AdbErrorCodes.ParseError, $"'{buffer[..4]}' is not a valid track-devices frame length.");
        }

        if (buffer.Length < 4 + length)
        {
            return Result<Frame?>.Success(null);
        }

        var payload = buffer.Substring(4, length);
        return Result<Frame?>.Success(new Frame(DeviceListParser.Parse(payload), 4 + length));
    }
}

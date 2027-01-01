using System;
using System.IO;
using HidSharp;
using HidSharp.Reports;
using Lume.Lighting.Profiles;
using Microsoft.Win32;

namespace Lume.Lighting.Aura;

internal static class Aura
{
    public static string? BoardName()
    {
        try
        {
            using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            string? model = (bios?.GetValue("BaseBoardProduct") as string)?.Trim();

            if (!string.IsNullOrEmpty(model) && model != "Default string" && model != "To be filled by O.E.M.")
            {
                return model;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            System.Diagnostics.Trace.WriteLine(error);
        }

        return null;
    }

    private static bool IsAuraInterface(HidDevice device)
    {
        if (device.GetMaxInputReportLength() != 65 || device.GetMaxOutputReportLength() != 65)
        {
            return false;
        }

        return device.GetReportDescriptor().DeviceItems
            .Any(item =>
                (device.ProductID != 0x19AF || item.Usages.GetAllValues().Contains(0xFF7200A1u)) &&
                item.Reports.Any(report => report.ReportID == 0xEC && report.ReportType == ReportType.Input && report.Length == 65) &&
                item.Reports.Any(report => report.ReportID == 0xEC && report.ReportType == ReportType.Output && report.Length == 65));
    }

    internal static HidStream Open(out AuraLayout layout)
    {
        var candidates = DeviceList.Local.GetHidDevices(0x0B05).Where(device => AuraLayout.IsMotherboard(device.ProductID)).ToList();

        var devices = candidates.Where(IsAuraInterface).ToList();

        if (devices.Count == 0)
        {
            if (candidates.Count != 0)
            {
                throw LightingError.Unsupported("IncompatibleHid", candidates[0].ProductID);
            }

            throw LightingError.Io("MissingAura");
        }

        if (devices.Count != 1)
        {
            throw LightingError.Unsupported("MultipleAura");
        }

        var device = devices[0];
        var stream = device.Open();

        try
        {
            stream.ReadTimeout = 800;
            stream.WriteTimeout = 800;
            layout = AuraLayout.Detect(device.ProductID, command => Read(stream, command), channel => Describe(stream, channel));

            if (!layout.HasEffect(Read(stream, 0xB2)[2]))
            {
                throw LightingError.Unsupported("InvalidMode", layout.Firmware);
            }

            return stream;
        }
        catch
        {
            stream.Dispose();

            throw;
        }
    }

    private static byte[] Describe(HidStream stream, byte channel)
    {
        stream.Write(AuraProtocol.Packet(0x31, channel));

        return Read(stream, 0xB1);
    }

    private static byte[] Read(HidStream stream, byte command)
    {
        stream.Write(AuraProtocol.Packet(command));

        var packet = new byte[65];

        if (stream.Read(packet) != packet.Length)
        {
            throw LightingError.Io("IncompleteReport");
        }

        AuraLayout.ValidateReply(packet, (byte)(command & 0x7F));

        return packet;
    }

    internal static bool Matches(HidStream stream, AuraLayout layout, LightingSetup setup, bool verifyColors = true)
    {
        if (setup.Individual && setup.Channels.Length != layout.Headers.Count)
        {
            return false;
        }

        // B2 reports an effect channel. The HID map provides the corresponding direct index.
        var mode = Read(stream, 0xB2);

        if (!layout.HasEffect(mode[2]))
        {
            return false;
        }

        var reported = layout.Headers.First(header => header.Effect == mode[2]);
        var expected = setup.ForHeader(reported.Direct);
        bool direct = !expected.Enabled || expected.Streaming;

        if (mode[6] != (direct ? 255 : expected.Mode) ||
            (!direct && (mode[7] != expected.Direction || mode[8] != expected.Speed)))
        {
            return false;
        }

        if (verifyColors)
        {
            foreach (var header in layout.Headers)
            {
                var output = setup.ForHeader(header.Direct);

                if (!output.Enabled || output.Streaming)
                {
                    continue;
                }

                var color = Describe(stream, header.Effect);

                if (color[2] != header.Effect || color[10] != output.R || color[11] != output.G || color[12] != output.B)
                {
                    return false;
                }
            }
        }

        return true;
    }

    public static void Apply(LightingSetup profile)
    {
        using var stream = Open(out var layout);

        foreach (var report in AuraProtocol.Encode(profile, layout))
        {
            stream.Write(report);
        }

        Thread.Sleep(250);

        if (!Matches(stream, layout, profile))
        {
            throw LightingError.Io("ConfirmFailed");
        }
    }
}

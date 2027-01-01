using System.IO;
using Microsoft.Win32;

namespace Lume.Shared;

internal enum BoardVendor { Unknown, Asus, Gigabyte, Msi, AsRock }

internal sealed record BoardInfo(BoardVendor Vendor, string Model)
{
    public string Product => this.Model.ToUpperInvariant();

    public string Manufacturer => this.Vendor switch
    {
        BoardVendor.Asus => "ASUS",
        BoardVendor.Gigabyte => "Gigabyte",
        BoardVendor.Msi => "MSI",
        BoardVendor.AsRock => "ASRock",
        _ => ""
    };

    // Keep the original ASUS recovery key compatible with earlier versions.
    public string RecoveryId => this.Vendor == BoardVendor.Asus ? this.Product : this.Manufacturer + "/" + this.Product;

    public static BoardInfo Read()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");

            return Identify(key?.GetValue("BaseBoardManufacturer") as string, key?.GetValue("BaseBoardProduct") as string);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            System.Diagnostics.Trace.WriteLine(error);

            return new BoardInfo(BoardVendor.Unknown, "");
        }
    }

    internal static BoardInfo Identify(string? manufacturer, string? model)
    {
        string name = model?.Trim() ?? "";

        if (name is "" or "Default string" or "To be filled by O.E.M.")
        {
            return new BoardInfo(BoardVendor.Unknown, "");
        }

        var vendor = manufacturer?.Trim().ToUpperInvariant() switch
        {
            "ASUSTEK COMPUTER INC." or "ASUS" => BoardVendor.Asus,
            "GIGABYTE TECHNOLOGY CO., LTD." or "GIGABYTE TECHNOLOGY CO., LTD" or "GIGABYTE" => BoardVendor.Gigabyte,
            "MICRO-STAR INTERNATIONAL CO., LTD." or "MICRO-STAR INTERNATIONAL CO., LTD" or "MSI" => BoardVendor.Msi,
            "ASROCK" => BoardVendor.AsRock,
            _ => BoardVendor.Unknown
        };

        return new BoardInfo(vendor, name);
    }
}

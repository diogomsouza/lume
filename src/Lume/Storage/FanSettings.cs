using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lume.Shared;

namespace Lume.Storage;

internal sealed record FanSettings(string Board, int Channels, FanMode Cpu, FanMode Case1, FanMode Case2)
{
    private static readonly string file = Path.Combine(AppPaths.DataFolder, "ventoinhas.json");
    private static readonly JsonSerializerOptions json = new()
    {
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter<FanMode>(allowIntegerValues: false) }
    };

    internal FanPlan Plan => new(this.Cpu, this.Case1, this.Case2);

    internal static FanSettings? Load(BoardInfo board)
    {
        if (board.Vendor == BoardVendor.Unknown || !File.Exists(file))
        {
            return null;
        }

        try
        {
            var settings = JsonSerializer.Deserialize<FanSettings>(File.ReadAllText(file), json);

            if (settings != null && settings.Board == board.RecoveryId && settings.Channels is >= 1 and <= 7 &&
                settings.Plan is { Valid: true, Active: true } plan && plan.Only(settings.Channels) == plan)
            {
                return settings;
            }

            Program.Log("Fan preferences do not match this board or its channels.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Program.Log(error.Message);
        }

        return null;
    }

    internal static void Save(BoardInfo board, FanStatus confirmed)
    {
        var plan = confirmed.Plan;

        if (!plan.Active)
        {
            File.Delete(file);
            return;
        }

        var settings = new FanSettings(board.RecoveryId, confirmed.Channels, plan.Cpu, plan.Case1, plan.Case2);
        Directory.CreateDirectory(AppPaths.DataFolder);
        string temp = file + ".tmp";

        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, json));
            File.Move(temp, file, true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}

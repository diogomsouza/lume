using System.IO;
using static Lume.Localization.Localizer;

namespace Lume.Lighting;

// A tooltip can outlive the language in which the controller was queried.
internal sealed record LightingError(string Key, params object[] Arguments)
{
    public override string ToString() => T(this.Key, this.Arguments);

    internal static object Detail(Exception error) => error.Data[typeof(LightingError)] ?? error.Message;

    internal static IOException Io(string key, params object[] args) =>
        new(T(key, args)) { Data = { [typeof(LightingError)] = new LightingError(key, args) } };

    internal static NotSupportedException Unsupported(string key, params object[] args) =>
        new(T(key, args)) { Data = { [typeof(LightingError)] = new LightingError(key, args) } };

    internal static TimeoutException Timeout(string key) =>
        new(T(key)) { Data = { [typeof(LightingError)] = new LightingError(key) } };
}

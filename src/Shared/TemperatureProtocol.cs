using System;
using System.Buffers.Binary;
using System.IO;
using System.Text.Json;

namespace Lume.Shared;

internal enum TemperatureKind { Package, Hottest, Average, Memory, Ssd, Drive, PerformanceCore, EfficiencyCore, Core }

internal sealed record TemperatureSample(TemperatureKind Kind, int Index, string Name, double Value);

internal static class TemperatureProtocol
{
    internal const string PipeName = "Lume.Temperatures.v1";
    internal const byte Poll = 1;
    private const int Limit = 32768;

    internal static byte[] Encode(TemperatureSample[] samples)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(samples);

        if (payload.Length > Limit)
        {
            throw new InvalidDataException("Temperature response is too large.");
        }

        var frame = new byte[sizeof(ushort) + payload.Length];

        BinaryPrimitives.WriteUInt16LittleEndian(frame, (ushort)payload.Length);
        payload.CopyTo(frame, sizeof(ushort));

        return frame;
    }

    internal static async Task<byte[]> ReadAsync(Stream input, CancellationToken token)
    {
        var header = new byte[sizeof(ushort)];

        await input.ReadExactlyAsync(header, token);

        int size = BinaryPrimitives.ReadUInt16LittleEndian(header);

        if (size is < 2 or > Limit)
        {
            throw new InvalidDataException("Invalid temperature response length.");
        }

        var frame = new byte[header.Length + size];

        header.CopyTo(frame, 0);
        await input.ReadExactlyAsync(frame.AsMemory(header.Length), token);

        return frame;
    }

    internal static TemperatureSample[] Decode(byte[] frame) =>
        JsonSerializer.Deserialize<TemperatureSample[]>(frame.AsSpan(sizeof(ushort))) ??
        throw new InvalidDataException("Invalid temperature response.");
}

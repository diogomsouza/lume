using System;
using System.Buffers.Binary;
using System.IO;

namespace Lume.Shared;

internal enum FanMode : byte { Normal, Turbo, Full }

internal enum FanState : byte
{
    Ready, AsusConflict, Restart, MissingDriver, Unsupported, SensorFault, Recovery, Offline, Monitoring, ControllerConflict
}

// Logical protocol order. The board map determines the three physical outputs.
internal readonly record struct FanPlan(FanMode Cpu, FanMode Case1, FanMode Case2)
{
    public bool Valid => this.Cpu <= FanMode.Full && this.Case1 <= FanMode.Full && this.Case2 <= FanMode.Full;

    public bool Active => this != default;

    public bool Mixed => this.Cpu != this.Case1 || this.Cpu != this.Case2;

    public FanMode this[int index] => index switch
    {
        0 => this.Cpu,
        1 => this.Case1,
        2 => this.Case2,
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    public static FanPlan All(FanMode mode) => new(mode, mode, mode);
}

internal readonly record struct FanStatus(FanState State, FanPlan Plan = default,
    int CpuRpm = 0, int OptionalRpm = 0, int Case1Rpm = 0, int Case2Rpm = 0)
{
    public bool HasReadings => this.State is FanState.Ready or FanState.Monitoring;
}

internal static class FanProtocol
{
    public const string PipeName = "Lume.Fans.v1";
    public const int RequestSize = 4;
    public const int ResponseSize = 12;

    public static byte[] Request(FanPlan? plan) => plan is { } p
        ? [1, (byte)p.Cpu, (byte)p.Case1, (byte)p.Case2]
        : [0, 0, 0, 0];

    private static FanPlan Plan(byte[] bytes)
    {
        var p = new FanPlan((FanMode)bytes[1], (FanMode)bytes[2], (FanMode)bytes[3]);

        return p.Valid ? p : throw new InvalidDataException("Invalid profile.");
    }

    public static FanPlan? ParseRequest(byte[] bytes)
    {
        var p = Plan(bytes);

        return bytes[0] switch
        {
            0 when !p.Active => null,
            1 => p,
            _ => throw new InvalidDataException("Invalid command.")
        };
    }

    public static byte[] Response(FanStatus value)
    {
        var bytes = new byte[ResponseSize];
        bytes[0] = (byte)value.State;
        bytes[1] = (byte)value.Plan.Cpu;
        bytes[2] = (byte)value.Plan.Case1;
        bytes[3] = (byte)value.Plan.Case2;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), EncodeRpm(value.CpuRpm));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), EncodeRpm(value.OptionalRpm));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), EncodeRpm(value.Case1Rpm));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(10), EncodeRpm(value.Case2Rpm));

        return bytes;
    }

    // Keep absent tachometers distinct from actual zero RPM in the existing frame.
    private static ushort EncodeRpm(int rpm) => rpm == -1 ? ushort.MaxValue : checked((ushort)rpm);

    private static int DecodeRpm(ReadOnlySpan<byte> field)
    {
        ushort value = BinaryPrimitives.ReadUInt16LittleEndian(field);

        return value == ushort.MaxValue ? -1 : value;
    }

    public static FanStatus ParseResponse(byte[] bytes)
    {
        if (bytes[0] > (byte)FanState.ControllerConflict)
        {
            throw new InvalidDataException("Unknown response.");
        }

        return new FanStatus((FanState)bytes[0], Plan(bytes), DecodeRpm(bytes.AsSpan(4)), DecodeRpm(bytes.AsSpan(6)), DecodeRpm(bytes.AsSpan(8)), DecodeRpm(bytes.AsSpan(10)));
    }
}

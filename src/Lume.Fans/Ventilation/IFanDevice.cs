using Lume.Shared;

namespace Lume.Fans.Ventilation;

internal readonly record struct FanReading(int[] Sources, int[] Modes, int[] Commands, int[] Rpm, int Temperature,
    FanState State = FanState.Ready)
{
    public bool Valid => this.State == FanState.Ready && this.Sources.Length == 3 &&
        this.Modes.Length == 3 && this.Commands.Length == 3 && this.Sources.All(s => s == 0x1C) &&
        this.Modes.All(m => m is 0 or 0x40) && this.Commands.All(c => c is >= 0 and <= 255);

    public bool Healthy => this.Temperature is >= 5 and <= 110 && this.Rpm.Length == 4 &&
        this.Rpm.All(speed => speed is >= 180 and <= 5000);

    public bool Automatic(int channel) => this.Modes[channel] == 0x40;
}

internal interface IFanDevice
{
    FanState Availability { get; }

    int Pending { get; set; }

    FanReading Read(bool controlsOnly = false);

    void Set(int channel, int? percent);

    void Close();
}

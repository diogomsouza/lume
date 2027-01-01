using Lume.Shared;

namespace Lume.Fans.Ventilation;

internal readonly record struct FanReading(int[] Sources, int[] Modes, int[] Commands, int[] Rpm, int Temperature,
    FanState State = FanState.Ready, FanBanks Banks = FanBanks.Asus)
{
    public bool Valid => this.State == FanState.Ready && this.Sources.Length == 3 &&
        this.Modes.Length == 3 && this.Commands.Length == 3 && this.Commands.All(c => c is >= 0 and <= 255) &&
        this.Known(0) && this.Known(1) && this.Known(2);

    public bool Healthy => this.Temperature is >= 5 and <= 110 && this.Rpm.Length == 4 &&
        this.Rpm[0] is >= 180 and <= 5000 && this.Rpm[2] is >= 180 and <= 5000 && this.Rpm[3] is >= 180 and <= 5000 &&
        (this.Banks != FanBanks.Asus || this.Rpm[1] is >= 180 and <= 5000);

    private bool Known(int channel) => (this.Automatic(channel) || this.Manual(channel)) && this.Banks switch
    {
        FanBanks.Asus => this.Sources[channel] == 0x1C,
        FanBanks.Nuvoton => this.Sources[channel] is 1 or 2 or 8 or 16 or 28,
        FanBanks.Ite8689 => (this.Sources[channel] & 7) == 7 && this.Sources[channel] != 0xFF,
        _ => false
    };

    public bool Manual(int channel) => this.Modes[channel] == (this.Banks == FanBanks.Ite8689 ? 0x7F : 0);

    public bool Automatic(int channel) => this.Banks switch
    {
        FanBanks.Asus => this.Modes[channel] == 0x40,
        FanBanks.Nuvoton => this.Modes[channel] is >= 0x40 and <= 0x4F,
        FanBanks.Ite8689 => this.Modes[channel] is >= 0x80 and < 0xFF,
        _ => false
    };
}

internal interface IFanDevice
{
    FanState Availability { get; }

    int Pending { get; set; }

    FanReading Read(bool controlsOnly = false);

    void Set(int channel, int? percent);

    void Close();
}

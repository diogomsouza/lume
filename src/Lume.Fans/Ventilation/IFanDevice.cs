using Lume.Shared;

namespace Lume.Fans.Ventilation;

internal readonly record struct FanReading(int[] Sources, int[] Modes, int[] Commands, int[] Rpm, int Temperature,
    FanState State = FanState.Ready, FanBanks Banks = FanBanks.Asus, int Channels = 7, bool Generic = false)
{
    public bool Includes(int channel) => (this.Channels & (1 << channel)) != 0;

    public bool Valid => this.State == FanState.Ready && this.Channels is >= 1 and <= 7 &&
        this.Sources.Length == 3 && this.Modes.Length == 3 && this.Commands.Length == 3 &&
        this.ValidChannel(0) && this.ValidChannel(1) && this.ValidChannel(2);

    private bool ValidChannel(int index) => !this.Includes(index) ||
        (this.Commands[index] is >= 0 and <= 255 && this.Known(index));

    public bool Healthy => this.Temperature is >= 5 and <= 110 && this.Rpm.Length == 4 &&
        (!this.Includes(0) || (Running(this.Rpm[0]) && (this.Banks != FanBanks.Asus || Running(this.Rpm[1])))) &&
        (!this.Includes(1) || Running(this.Rpm[2])) && (!this.Includes(2) || Running(this.Rpm[3]));

    private static bool Running(int rpm) => rpm is >= 180 and <= 5000;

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

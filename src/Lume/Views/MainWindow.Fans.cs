using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Lume.Lighting;
using Lume.ServiceClient;
using Lume.Shared;
using Lume.Storage;
using static Lume.Localization.Localizer;

namespace Lume.Views;

public partial class MainWindow
{
    private readonly FanControl fans = new();
    private readonly DispatcherTimer heartbeat = new();
    private FanStatus fanStatus = new(FanState.Offline);
    private FanPlan? customFans;
    private FanSettings? startupFans;
    private int startupRetries;
    private Task? poll;
    private bool applyingFans;

    internal event Action<string>? FanWarning;

    internal void RestoreFans(FanSettings saved)
    {
        this.startupFans = saved;
        this.PollFans();
    }

    private void RefreshVentilation(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (this.IsVisible)
        {
            if (!this.FanButtons.IsEnabled && !this.applyingFans)
            {
                this.ShowFanMessage("CheckingFans");
            }

            this.PollFans();
        }
        else
        {
            this.FanPopup.IsOpen = false;

            if (!this.fanStatus.Plan.Active && this.startupFans == null && !this.applyingFans && this.poll == null)
            {
                this.DisconnectFans();
            }
        }
    }

    internal void DisconnectFans()
    {
        this.startupFans = null;
        this.heartbeat.Stop();
        this.fans.Dispose();

        this.FanButtons.IsEnabled = false;
    }

    // Renew through the dispatcher so an unresponsive UI also loses control.
    private async void PollFans()
    {
        if (this.applyingFans || this.poll != null)
        {
            return;
        }

        this.heartbeat.Stop();

        this.poll = this.UpdateFans(null);

        try
        {
            await this.poll;
        }
        finally
        {
            this.poll = null;
        }
    }

    private string FanLevel => this.fanStatus.State switch
    {
        FanState.Ready => "Complete",
        FanState.Partial => "Partial",
        _ => "Monitoring"
    };

    private async Task UpdateFans(FanPlan? plan)
    {
        var status = await this.fans.Exchange(plan);
        bool restoreFailed = false;

        // Retry only the startup query while the service is coming online.
        // Consume the preference before sending a command so reconnects never replay it.
        if (this.startupFans is { } saved && (status.State != FanState.Offline || this.startupRetries++ >= 2))
        {
            this.startupFans = null;

            if (status.CanControl && status.Channels == saved.Channels && !status.Plan.Active)
            {
                status = await this.fans.Exchange(saved.Plan);
            }

            restoreFailed = !status.CanControl || status.Channels != saved.Channels || status.Plan != saved.Plan;
        }

        bool lostControl = this.fanStatus.Plan.Active && !status.CanControl;
        bool changed = this.fanStatus.State != status.State || this.fanStatus.Channels != status.Channels;
        this.fanStatus = status;

        if (changed)
        {
            this.UpdateBoardTip();
        }

        bool ready = status.CanControl;
        this.FanButtons.IsEnabled = ready;
        this.ShowFanSelection();

        if (status.HasReadings)
        {
            static string Speed(int rpm) => rpm < 0 ? "—" : rpm.ToString();

            var speeds = new
            {
                CpuHeader = status.Generic ? "FAN 1" : FanHeaders.Cpu,
                CpuLabel = status.Generic ? "FAN1" : "CPU",
                Case1Header = status.Generic ? "FAN 2" : $"{FanHeaders.Case}_FAN1",
                Case2Header = status.Generic ? "FAN 3" : $"{FanHeaders.Case}_FAN2",
                Case1Label = status.Generic ? "FAN2" : FanHeaders.Case + "1",
                Case2Label = status.Generic ? "FAN3" : FanHeaders.Case + "2",
                OptionalVisibility = !status.Generic && (FanHeaders.SharedCpu || status.OptionalRpm >= 0) ? Visibility.Visible : Visibility.Collapsed,
                CpuRpm = Speed(status.CpuRpm),
                OptionalRpm = Speed(status.OptionalRpm),
                Case1Rpm = Speed(status.Case1Rpm),
                Case2Rpm = Speed(status.Case2Rpm)
            };

            string level = this.FanLevel;

            this.FanMonitoring.SetResourceReference(TextBlock.TextProperty, "Lang." + level);
            this.FanMonitoring.SetResourceReference(ToolTipProperty, "Lang." + level + "Tip");

            this.FanMonitoring.Foreground = ready ? (Brush)this.Resources["Mint"] : (Brush)this.Resources["Muted"];
            this.FanMonitoring.Visibility = Visibility.Visible;
            this.FanReadings.DataContext = speeds;
            this.FanReadings.Visibility = Visibility.Visible;
            this.FanNotice.Visibility = Visibility.Collapsed;
            System.Windows.Automation.AutomationProperties.SetName(this.FanReadings,
                T(status.Generic ? "NumberedSpeeds" : "SpeedSummary", speeds.CpuRpm, speeds.Case1Rpm, speeds.Case2Rpm));

            if (restoreFailed)
            {
                this.FanWarning?.Invoke(T("FanRestoreSkipped"));
            }
        }
        else
        {
            this.ShowFanError(status.State, lostControl || restoreFailed);
        }

        // A new window open will retry hardware detection on unsupported boards.
        if ((this.IsVisible && status.State != FanState.Unsupported) || status.Plan.Active || this.startupFans != null)
        {
            this.heartbeat.Interval = TimeSpan.FromSeconds(status.HasReadings ? 1 : 5);
            this.heartbeat.Start();
        }
        else
        {
            this.DisconnectFans();
        }
    }

    private void ShowFanError(FanState state, bool lostControl)
    {
        string message = state switch
        {
            FanState.AsusConflict => "AsusConflict",
            FanState.ControllerConflict => "ControllerConflict",
            FanState.Restart => "Restart",
            FanState.Recovery => "Recovery",
            FanState.MissingDriver => "MissingDriver",
            FanState.Unsupported => "Unsupported",
            FanState.SensorFault => "SensorFault",
            _ => "FanOffline"
        };

        this.ShowFanMessage(message, message + "Tip");

        if (lostControl && !this.IsVisible)
        {
            this.FanWarning?.Invoke(T(message));
        }
    }

    private void ShowFanMessage(string message, string? detail = null)
    {
        this.FanMonitoring.Visibility = Visibility.Collapsed;
        this.FanPopup.IsOpen = false;
        this.FanReadings.Visibility = Visibility.Collapsed;
        this.FanFeedback.SetResourceReference(TextBlock.TextProperty, "Lang." + message);

        if (detail == null)
        {
            this.FanFeedback.ToolTip = null;
        }
        else
        {
            this.FanFeedback.SetResourceReference(ToolTipProperty, "Lang." + detail);
        }

        this.FanFeedback.Foreground = detail == null ? (Brush)this.Resources["Muted"] : Brushes.SandyBrown;
        this.FanNotice.Visibility = Visibility.Visible;
    }

    private void OpenFanDetails(object sender, RoutedEventArgs e)
    {
        this.FanPopup.IsOpen = !this.FanPopup.IsOpen;
    }

    private void FanDetailsKeyDown(object sender, KeyEventArgs e)
    {
        if (this.FanPopup.IsOpen && e.Key is Key.Escape or Key.Tab)
        {
            this.FanPopup.IsOpen = false;
            e.Handled = e.Key == Key.Escape;
        }
    }

    private void ShowFanSelection()
    {
        bool ready = this.fanStatus.CanControl;
        int channels = this.fanStatus.Channels;
        var current = this.fanStatus.Plan;
        bool turbo = current == FanPlan.All(FanMode.Turbo).Only(channels);
        bool full = current == FanPlan.All(FanMode.Full).Only(channels);
        bool mixed = current.Active && !turbo && !full;
        this.NormalFan.IsChecked = ready && !current.Active;
        this.TurboFan.IsChecked = ready && turbo;
        this.FullFan.IsChecked = ready && full;
        this.CustomFan.IsChecked = ready && mixed;
        this.Preview.SetRotation(!ready ? 0 : mixed ? 1.5 : full ? 3.5 : turbo ? 2 : 1);
    }

    private async void ChooseFanProfile(object sender, RoutedEventArgs e)
    {
        if (e.Source is not RadioButton button || this.applyingFans)
        {
            return;
        }

        this.ShowFanSelection();

        int channels = this.fanStatus.Channels;
        FanPlan requested;

        if (button == this.CustomFan)
        {
            var editor = new FanEditor(this.customFans ?? this.fanStatus.Plan, channels) { Owner = this };

            if (editor.ShowDialog() != true)
            {
                return;
            }

            requested = editor.Profiles;
        }
        else
        {
            requested = FanPlan.All(button == this.FullFan ? FanMode.Full : button == this.TurboFan ? FanMode.Turbo : FanMode.Normal);
        }

        this.applyingFans = true;
        this.FanButtons.IsEnabled = false;

        try
        {
            if (this.poll != null)
            {
                await this.poll;
            }

            if (!this.fanStatus.CanControl || this.fanStatus.Channels != channels)
            {
                return;
            }

            this.heartbeat.Stop();

            this.FanButtons.IsEnabled = false;
            this.ShowFanMessage("ConfirmingFans");
            requested = requested.Only(channels);
            await this.UpdateFans(requested);

            if (!this.fanStatus.CanControl || this.fanStatus.Channels != channels || this.fanStatus.Plan != requested)
            {
                return;
            }

            if (button == this.CustomFan)
            {
                this.customFans = requested;
            }

            try
            {
                FanSettings.Save(Playback.Board, this.fanStatus);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Program.Log(error.Message);
                this.FanWarning?.Invoke(T("SavePreferenceError"));
            }
        }
        finally
        {
            this.applyingFans = false;
        }
    }
}

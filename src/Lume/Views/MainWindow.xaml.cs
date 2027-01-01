using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Lume.Controls;
using Lume.Lighting;
using Lume.Lighting.Profiles;
using Lume.Lighting.Usb;
using Lume.Localization;
using Lume.ServiceClient;
using Lume.Storage;
using static Lume.Localization.Localizer;

namespace Lume.Views;

public partial class MainWindow : Window
{
    private static readonly Dictionary<byte, (string Key, string Icon)> modes = new()
    {
        [1] = ("Static", "M12,2 A10,10 0 1 1 11.99,2 M12,8 A4,4 0 1 1 11.99,8"),
        [2] = ("Breathing", "M1,13 L6,13 10,4 15,20 18,13 23,13"),
        [3] = ("Blink", "M14,1 L4,14 11,14 10,23 20,9 13,9 Z"),
        [4] = ("Cycle", "M3,10 A9,9 0 0 1 20,7 L20,3 M20,7 L16,7 M21,14 A9,9 0 0 1 4,17 L4,21 M4,17 L8,17"),
        [5] = ("Rainbow", "M1,17 A11,11 0 0 1 23,17 M5,17 A7,7 0 0 1 19,17 M9,17 A3,3 0 0 1 15,17"),
        [13] = ("Storm", "M10,3 Q11,12 19,13 Q11,14 10,23 Q9,14 1,13 Q9,12 10,3 Z M19,1 L19,7 M16,4 L22,4")
    };

    private LightingSetup setup;
    private int selected;
    private int headerCount;

    private Profile Draft
    {
        get => this.setup.ForHeader(this.selected);
        set => this.setup = this.setup.Edit(this.selected, value);
    }

    private bool busy;
    private readonly MenuItem windowsLanguage = new();
    private readonly TemperatureMonitor temperatures;
    private readonly Task<Exception?> lightingReady;

    internal event Action? LanguageChanged;

    internal MainWindow(TemperatureMonitor temperatures, Task<Exception?> lightingReady)
    {
        this.lightingReady = lightingReady;
        this.InitializeComponent();

        foreach (var language in Localizer.Languages)
        {
            this.LanguageButton.ContextMenu.Items.Add(new MenuItem
            {
                Header = language.Name,
                Tag = language.Code,
                Language = Localizer.LanguageTag(language.Code),
                IsCheckable = true
            });
        }

        this.windowsLanguage.Header = T("WindowsLanguage");
        this.windowsLanguage.Language = Localizer.LanguageTag(Localizer.Active);
        this.LanguageButton.ContextMenu.Items.Add(this.windowsLanguage);

        this.temperatures = temperatures;
        this.temperatures.Updated += this.ShowTemperatures;
        this.ShowTemperatures();

        this.MaxHeight = SystemParameters.WorkArea.Height;
        this.MaxWidth = Math.Min(SystemParameters.WorkArea.Width, this.MaxHeight * 836 / 706);
        this.heartbeat.Tick += (_, _) => this.PollFans();
        this.IsVisibleChanged += this.RefreshVentilation;

        if (Playback.Board.Model is { Length: > 0 } model)
        {
            this.Board.Text = model;
        }

        this.UpdateBoardTip();

        try
        {
            this.setup = LightingStore.Load();
        }
        catch (Exception error) when (error is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            this.setup = new LightingSetup(new Profile(true, 1, 0, 0, 92, 234, 197));
        }

        foreach (var (mode, effect) in modes)
        {
            var button = new RadioButton { Tag = mode };
            var content = new StackPanel();
            var icon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(effect.Icon),
                StrokeThickness = 1.8,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 26,
                Height = 26,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            icon.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = button });
            content.Children.Add(icon);

            var name = new TextBlock { Margin = new Thickness(0, 5, 0, 0), FontSize = 13 };

            name.SetResourceReference(TextBlock.TextProperty, "Lang." + effect.Key);
            content.Children.Add(name);

            button.Content = content;
            button.Click += this.ChangeMode;
            button.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, "Lang." + effect.Key);
            this.Effects.Children.Add(button);
        }

        foreach (string hex in new[] { "#FF435F", "#FF923C", "#FFE15D", "#2BFF79", "#39DFE8", "#398DFF", "#A078FF", "#FF67CA", "#FFFFFF" })
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var button = new Button
            {
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                Width = 40,
                Height = 35,
                ToolTip = hex,
                Content = new Ellipse { Width = 28, Height = 28, Fill = new SolidColorBrush(color) }
            };

            button.Click += (_, _) => this.SetColor(color);
            System.Windows.Automation.AutomationProperties.SetName(button, hex);
            this.Palette.Children.Add(button);
        }

        this.LoadTiming();
        this.Refresh();

        this.Loaded += this.CheckController;
        this.Closing += (_, e) =>
        {
            e.Cancel = true;
            this.Hide();
        };
    }

    internal bool IsApplying => this.busy || this.applyingFans;

    private void OpenLanguageMenu(object sender, RoutedEventArgs e)
    {
        var menu = this.LanguageButton.ContextMenu;
        menu.PlacementTarget = this.LanguageButton;
        menu.HorizontalOffset = this.LanguageButton.ActualWidth - menu.MinWidth;
        menu.IsOpen = true;
    }

    private void LanguageMenuOpened(object sender, RoutedEventArgs e)
    {
        this.windowsLanguage.IsEnabled = Localizer.Preference != null;

        foreach (MenuItem item in this.LanguageButton.ContextMenu.Items)
        {
            item.IsChecked = item.Tag as string == Localizer.Active;
        }
    }

    private void SelectLanguage(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not MenuItem item)
        {
            return;
        }

        Localizer.Select(item.Tag as string);

        this.windowsLanguage.Header = T("WindowsLanguage");
        this.windowsLanguage.Language = Localizer.LanguageTag(Localizer.Active);
        this.UpdateBoardTip();
        this.RefreshTargets();
        this.RefreshEffectLabels();
        this.HoldTime.UpdateLabel(T("TimePerPair"));
        this.FadeTime.UpdateLabel(T("Transition"));

        if (!this.busy && this.Draft.Enabled && this.PairTimes.Visibility == Visibility.Visible && !this.ApplyButton.IsEnabled)
        {
            this.UpdateTimingStatus(false);
        }

        this.ShowTemperatures();

        this.LanguageChanged?.Invoke();
    }

    private void ShowTemperatures()
    {
        this.CpuTemperature.Text = TemperatureMonitor.Display(this.temperatures.Cpu);
        this.RamTemperature.Text = TemperatureMonitor.Display(this.temperatures.Ram);
        this.SsdTemperature.Text = TemperatureMonitor.Display(this.temperatures.Ssd);
        string summary = $"CPU {this.CpuTemperature.Text}, RAM {this.RamTemperature.Text}, SSD {this.SsdTemperature.Text}";

        System.Windows.Automation.AutomationProperties.SetName(this.TemperaturesButton, T("Temperatures") + ". " + summary);
    }

    private void OpenTemperatures(object sender, RoutedEventArgs e)
    {
        new TemperaturesWindow(this.temperatures) { Owner = this }.ShowDialog();
    }

    private void LoadTiming()
    {
        this.HoldTime.Changed -= this.ChangeTiming;
        this.FadeTime.Changed -= this.ChangeTiming;
        this.HoldTime.Configure(T("TimePerPair"), 1, Profile.MaxHoldSeconds, this.Draft.StarHoldSeconds);
        this.FadeTime.Configure(T("Transition"), 0, Profile.MaxFadeSeconds, this.Draft.StarFadeSeconds);

        this.HoldTime.Changed += this.ChangeTiming;
        this.FadeTime.Changed += this.ChangeTiming;
    }

    private void SetStatus(string key, bool warning = false, object? detail = null)
    {
        this.Status.SetResourceReference(TextBlock.TextProperty, "Lang." + key);

        this.Status.ToolTip = detail;
        this.StatusIcon.Stroke = warning ? Brushes.SandyBrown : (Brush)this.Resources["Mint"];
        this.StatusIcon.Data = Geometry.Parse(warning ? "M8,3 V9 M8,13 V13.5" : "M2,9 L6,13 15,4");
    }

    private void ShowChanges()
    {
        this.Status.SetResourceReference(TextBlock.TextProperty, "Lang.Unsaved");

        this.Status.ToolTip = null;
        this.StatusIcon.Stroke = (Brush)this.Resources["Mint"];
        this.StatusIcon.Data = Geometry.Parse("M2,11 L11,2 15,6 6,15 2,15 Z M9,4 L13,8");
    }

    private void ChangeMode(object sender, RoutedEventArgs e)
    {
        this.Draft = this.Draft with { Mode = (byte)((RadioButton)sender).Tag, Direction = 0 };
        this.Refresh();
    }

    private void ChangeSpeed(object sender, RoutedEventArgs e)
    {
        this.Draft = this.Draft with { Speed = byte.Parse((string)((RadioButton)sender).Tag) };
        this.Refresh();
    }

    private void ChangeTiming()
    {
        if (this.HoldTime.Seconds is int hold && this.FadeTime.Seconds is int fade)
        {
            this.Draft = this.Draft with { StarHoldSeconds = hold, StarFadeSeconds = fade };
            this.Preview.Show(this.Draft);
        }

        this.UpdateTimingStatus();
    }

    private void UpdateTimingStatus(bool edited = true)
    {
        bool valid = this.HoldTime.Seconds.HasValue && this.FadeTime.Seconds.HasValue;
        this.ApplyButton.IsEnabled = valid;

        if (!valid)
        {
            bool duration = this.HoldTime.Seconds is null;
            string key = duration ? "InvalidDuration" : "InvalidTransition";

            this.SetStatus(key, true);

            this.Status.Text = T(key, duration ? Profile.MaxHoldSeconds : Profile.MaxFadeSeconds);

            return;
        }

        if (edited)
        {
            this.ShowChanges();
        }
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e)
    {
        SystemCommands.MinimizeWindow(this);
    }

    private void CloseWindow(object sender, RoutedEventArgs e)
    {
        this.Close();
    }

    private void ChangePower(object sender, RoutedEventArgs e)
    {
        this.Draft = this.Draft with { Enabled = this.Power.IsChecked == true };
        this.Refresh();
    }

    private void TurnOn(object sender, RoutedEventArgs e)
    {
        this.Draft = this.Draft with { Enabled = true };
        this.Refresh();
    }

    private void RefreshEffectLabels()
    {
        var palette = this.Draft.ActivePalette;
        this.SpeedLabel.Text = T(palette?.Paired == true ? "FlashRate" : "EffectSpeed");
        this.ColorLabel.Text = T(palette == null ? "Color" : palette.Paired ? "Pairs" : "Sequence");
        this.EffectTitle.Text = T(this.Draft.Enabled ? modes[this.Draft.Mode].Key : "LedsOff");

        if (palette != null)
        {
            this.ShowPalette(palette);
        }
    }

    private void Refresh(bool edited = true)
    {
        this.RefreshTargets();

        var palette = this.Draft.ActivePalette;
        bool timed = palette?.Paired == true;
        this.Power.IsChecked = this.Draft.Enabled;
        this.Controls.Visibility = this.Draft.Enabled ? Visibility.Visible : Visibility.Collapsed;
        this.OffPanel.Visibility = this.Draft.Enabled ? Visibility.Collapsed : Visibility.Visible;
        this.SpeedPanel.Visibility = this.Draft.Mode != 1 ? Visibility.Visible : Visibility.Collapsed;
        this.Palette.Visibility = this.Pick.Visibility = palette == null ? Visibility.Visible : Visibility.Collapsed;
        this.PalettePanel.Visibility = palette == null ? Visibility.Collapsed : Visibility.Visible;
        this.PairTimes.Visibility = timed ? Visibility.Visible : Visibility.Collapsed;
        this.RefreshEffectLabels();

        this.Hex.Text = $"#{this.Draft.R:X2}{this.Draft.G:X2}{this.Draft.B:X2}";
        this.Swatch.Fill = new SolidColorBrush(this.Draft.ToColor());

        foreach (RadioButton button in this.Effects.Children)
        {
            button.IsChecked = (byte)button.Tag == this.Draft.Mode;
        }

        foreach (RadioButton button in this.Speeds.Children)
        {
            button.IsChecked = (string)button.Tag == this.Draft.Speed.ToString();
        }

        this.Preview.Show(this.Draft);

        if (timed && this.Draft.Enabled)
        {
            this.UpdateTimingStatus(edited);

            return;
        }

        this.ApplyButton.IsEnabled = true;

        if (edited)
        {
            this.ShowChanges();
        }
    }

    private async void Apply(object sender, RoutedEventArgs e)
    {
        if (this.busy)
        {
            return;
        }

        this.busy = true;
        this.ApplyButton.IsEnabled = this.Power.IsEnabled = this.Controls.IsEnabled = false;
        this.ControlMode.IsEnabled = this.Targets.IsEnabled = this.OffPanel.IsEnabled = false;
        this.SetStatus("Applying");

        try
        {
            await this.lightingReady;
            var (count, description, _, support) = await Task.Run(() => Playback.Inspect());

            if (this.setup.Individual && count != this.setup.Channels.Length)
            {
                this.ShowController(count, description, support);

                return;
            }

            this.ShowController(count, description, support);

            if (support == LightingSupport.BasicEffects && this.setup.Streaming)
            {
                this.SetStatus("BasicEffectsTip", true);

                return;
            }

            var pending = this.setup;

            await Task.Run(() => Playback.Apply(pending));
            this.SetStatus("Saved");
        }
        catch (NotSupportedException error)
        {
            this.ShowDetectionError(error);
        }
        catch (Exception error)
        {
            this.SetStatus("ApplyFailed", true, LightingError.Detail(error));
        }
        finally
        {
            this.busy = false;
            this.ControlMode.IsEnabled = this.Targets.IsEnabled = this.OffPanel.IsEnabled = true;
            this.ApplyButton.IsEnabled = this.Power.IsEnabled = true;
            this.Controls.IsEnabled = true;
        }
    }
}

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Lume.Controls;
using Lume.Lighting;
using Lume.Lighting.Profiles;
using static Lume.Localization.Localizer;

namespace Lume.Views;

public partial class MainWindow
{
    private async void CheckController(object sender, RoutedEventArgs e)
    {
        this.SetStatus("CheckingLighting");

        var initial = this.setup;

        try
        {
            var (count, description, matches) = await Task.Run(() => Playback.Inspect(initial));

            if (!this.busy)
            {
                this.ShowController(count, description);
            }

            if (this.setup == initial && !this.busy && this.ApplyButton.IsEnabled)
            {
                this.SetStatus(matches switch { true => "Active", false => "DifferentProfile", null => "ControllerReady" }, matches == false);
            }
        }
        catch (Exception error)
        {
            if (!this.busy)
            {
                this.ShowDetectionError(error);
            }
        }
    }

    private void ShowDetectionError(Exception error)
    {
        this.headerCount = 0;
        this.RefreshTargets();

        this.HeaderInfo.SetResourceReference(TextBlock.TextProperty, "Lang.Unconfirmed");

        this.HeaderInfo.ToolTip = LightingError.Detail(error);
        this.UpdateBoardTip();
        this.SetStatus("ControllerError", true, this.HeaderInfo.ToolTip);
    }

    private void ShowController(int count, string description)
    {
        this.headerCount = count;
        this.selected = Math.Min(this.selected, count - 1);

        if (this.setup.Individual && this.setup.Channels.Length != count)
        {
            this.setup = this.setup.SelectIndividual(count);
            this.LoadTiming();
            this.Refresh();
            this.SetStatus("HeaderCountChanged", true);
        }

        this.RefreshTargets();

        this.HeaderInfo.ToolTip = description;
        this.UpdateBoardTip();
    }

    private void UpdateBoardTip()
    {
        this.Board.ToolTip = this.headerCount > 0 ? this.Board.Text + "\n" + this.HeaderInfo.ToolTip : this.Board.Text;
    }

    private void SelectTarget(object sender, RoutedEventArgs e)
    {
        int index = sender == this.Individual ? this.selected : Convert.ToInt32(((RadioButton)sender).Tag);

        if (index == (this.setup.Individual ? this.selected : -1))
        {
            return;
        }

        bool modeChanged = this.setup.Individual != (index >= 0);

        if (index < 0)
        {
            this.setup = this.setup with { Individual = false };
        }
        else
        {
            this.setup = this.setup.SelectIndividual(this.headerCount);
            this.selected = index;
        }

        this.LoadTiming();
        this.Refresh(modeChanged || !this.ApplyButton.IsEnabled);
    }

    private static Brush TargetBrush(Profile output)
    {
        if (!output.Enabled)
        {
            return new SolidColorBrush(Color.FromRgb(65, 70, 84));
        }

        var palette = output.ActivePalette;

        if (palette == null)
        {
            return new SolidColorBrush(output.ToColor());
        }

        int[] colors = palette.Colors;

        if (colors.Length == 1)
        {
            return new SolidColorBrush(LightingColors.FromRgb(colors[0]));
        }

        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };

        for (int i = 0; i < colors.Length; i++)
        {
            brush.GradientStops.Add(new GradientStop(LightingColors.FromRgb(colors[i]), (double)i / (colors.Length - 1)));
        }

        return brush;
    }

    private void RefreshTargets()
    {
        bool individual = this.setup.Individual;
        this.Synchronize.IsChecked = !individual;
        this.Individual.IsChecked = individual;
        this.Individual.IsEnabled = this.headerCount > 0;
        bool showTargets = individual && this.headerCount > 0;
        this.Targets.Visibility = showTargets ? Visibility.Visible : Visibility.Collapsed;
        this.HeaderInfo.Visibility = showTargets ? Visibility.Collapsed : Visibility.Visible;
        string connector = $"ARGB {this.selected + 1}";
        this.Power.Content = individual
            ? T(this.Draft.Enabled ? "HeaderOn" : "HeaderOff", connector)
            : T(this.Draft.Enabled ? "LedsOn" : "LedsOff");

        this.Power.ToolTip = individual ? T("ToggleHeader", connector) : T("ToggleAll");
        System.Windows.Automation.AutomationProperties.SetName(this.Power, (string)this.Power.ToolTip);

        this.OffTitle.Text = (string)this.Power.Content;
        this.OffEffect.Text = T("KeepEffect", T(modes[this.Draft.Mode].Key));
        this.EnableOutput.Content = individual ? T("TurnOnHeader", connector) : T("TurnOnLeds");

        if (this.headerCount == 0)
        {
            return;
        }

        this.HeaderInfo.Text = this.headerCount == 1 ? T("OneHeader") : T("Headers", this.headerCount);

        if (!individual)
        {
            return;
        }

        if (this.Targets.Children.Count != this.headerCount)
        {
            this.Targets.Children.Clear();

            for (int i = 0; i < this.headerCount; i++)
            {
                var target = new RadioButton { Tag = i, GroupName = "Target" };
                target.Click += this.SelectTarget;
                this.Targets.Children.Add(target);
            }
        }

        for (int i = 0; i < this.headerCount; i++)
        {
            var output = this.setup.ForHeader(i);
            string effect = T(output.Enabled ? modes[output.Mode].Key : "Off");
            var target = (RadioButton)this.Targets.Children[i];
            target.IsChecked = this.selected == i;
            target.ToolTip = $"ARGB {i + 1} · {effect}";
            System.Windows.Automation.AutomationProperties.SetName(target, $"ARGB {i + 1} · {effect}");

            var content = new StackPanel { Orientation = Orientation.Horizontal };

            content.Children.Add(new Ellipse
            {
                Width = 11,
                Height = 11,
                Margin = new Thickness(0, 0, 6, 0),
                Fill = TargetBrush(output),
                Stroke = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255))
            });

            content.Children.Add(new TextBlock { Text = $"ARGB {i + 1}", FontSize = 12 });

            target.Content = content;
        }
    }
}

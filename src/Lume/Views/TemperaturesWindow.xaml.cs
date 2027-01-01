using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Lume.ServiceClient;
using static Lume.Localization.Localizer;

namespace Lume.Views;

public partial class TemperaturesWindow : Window
{
    private readonly TemperatureMonitor monitor;
    private readonly ListCollectionView view;

    internal TemperaturesWindow(TemperatureMonitor monitor)
    {
        this.InitializeComponent();

        this.MaxHeight = SystemParameters.WorkArea.Height;
        this.monitor = monitor;
        this.view = new ListCollectionView(monitor.Rows);
        this.view.SortDescriptions.Add(new SortDescription(nameof(TemperatureRow.Kind), ListSortDirection.Ascending));
        this.view.SortDescriptions.Add(new SortDescription(nameof(TemperatureRow.Index), ListSortDirection.Ascending));
        this.view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(TemperatureRow.Section)));

        this.view.Filter = item => ((TemperatureRow)item).IsCore == (this.Cores.IsChecked == true);
        this.Rows.ItemsSource = this.view;
        this.Cores.Checked += this.ChangeTab;
        this.Cores.Unchecked += this.ChangeTab;
        this.monitor.Updated += this.RefreshStatus;
        this.Closed += (_, _) => this.monitor.Updated -= this.RefreshStatus;
        this.RefreshStatus();
    }

    private void ChangeTab(object sender, RoutedEventArgs e)
    {
        this.view.Refresh();
        this.ListScroll.ScrollToTop();
        this.RefreshStatus();
    }

    private void RefreshStatus()
    {
        this.Status.Text = this.monitor.Status;
        this.Empty.Visibility = this.view.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        this.Empty.Text = T(this.monitor.Waiting ? "Waiting" : this.monitor.Started.HasValue ? "NoTabSensors" : "NoReadings");

        this.StateDot.Fill = this.monitor.Rows.Any(r => r.Current.HasValue) ? (Brush)this.Resources["Mint"] : Brushes.SandyBrown;
    }
}

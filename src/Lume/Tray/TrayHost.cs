using System;
using System.Drawing;
using System.IO;
using System.Windows;
using Lume.Lighting;
using Lume.Localization;
using Lume.ServiceClient;
using Lume.Storage;
using Lume.Views;
using static Lume.Localization.Localizer;
using Forms = System.Windows.Forms;

namespace Lume.Tray;

internal static class TrayHost
{
    private const string ShowEvent = @"Local\Lume-ShowWindow";

    public static int Run(bool interactive)
    {
        var settings = TraySettings.Load();
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEvent, out bool firstListener);
        using var instance = new Mutex(true, @"Local\Lume-TUF-B860M", out bool owner);

        if (!owner)
        {
            if (interactive && firstListener)
            {
                Localizer.Select(settings.Language);
                MessageBox.Show(T("PreviousVersion"), "Lume");
            }
            else if (interactive)
            {
                show.Set();
            }

            return 0;
        }

        Forms.WindowsFormsSynchronizationContext.AutoInstall = false;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        Localizer.Select(settings.Language);

        MainWindow? window = null;
        using var icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!)
            ?? throw new IOException(T("IconError"));

        using var logo = icon.ToBitmap();
        using var menu = new TrayMenu(logo);
        using var tray = new Forms.NotifyIcon { Text = T("AppTitle"), Icon = icon, ContextMenuStrip = menu };
        using var temperatures = new TemperatureMonitor();
        using var temperatureIcon = new TemperatureIcon(tray, icon);
        menu.TemperatureItem.Checked = settings.ShowCpuTemperature;
        void UpdateIcon() => temperatureIcon.Update(temperatures, menu.TemperatureItem.Checked);

        void SavePreferences()
        {
            UpdateIcon();

            try
            {
                new TraySettings(menu.TemperatureItem.Checked, Localizer.Preference).Save();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Program.Log(error.Message);
                tray.ShowBalloonTip(5000, "Lume", T("SavePreferenceError"), Forms.ToolTipIcon.Warning);
            }
        }

        temperatures.Updated += UpdateIcon;
        menu.TemperatureItem.CheckedChanged += (_, _) => SavePreferences();

        void Open()
        {
            if (app.Dispatcher.HasShutdownStarted)
            {
                return;
            }

            if (window == null)
            {
                window = new MainWindow(temperatures);
                window.FanWarning += message => tray.ShowBalloonTip(5000, "Lume · " + T("Fans"), message, Forms.ToolTipIcon.Warning);
                window.LanguageChanged += () =>
                {
                    menu.UpdateLanguage();
                    SavePreferences();
                };
            }

            if (!window.IsVisible)
            {
                window.Show();
            }

            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }

            window.Activate();
        }

        menu.OpenItem.Click += (_, _) => Open();
        menu.ExitItem.Click += (_, _) =>
        {
            if (window?.IsApplying == true)
            {
                tray.ShowBalloonTip(3000, "Lume", T("WaitBeforeExit"), Forms.ToolTipIcon.Info);

                return;
            }

            try
            {
                Playback.Stop();
                app.Shutdown();
            }
            catch (IOException error)
            {
                Program.Log(error.Message);
                tray.ShowBalloonTip(3000, "Lume", error.Message, Forms.ToolTipIcon.Error);
            }
        };

        tray.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                Open();
            }
        };

        var activation = ThreadPool.RegisterWaitForSingleObject(show, (_, _) =>
        {
            app.Dispatcher.BeginInvoke(Open);
        }, null, Timeout.Infinite, false);

        try
        {
            tray.Visible = true;
            app.Startup += async (_, _) =>
            {
                temperatures.Start();

                if (interactive)
                {
                    Open();
                }

                try
                {
                    var profile = LightingStore.Load();

                    if (!interactive || (Playback.NeedsStream(profile) && !Playback.IsActive))
                    {
                        await Task.Run(() => Playback.Run(profile, save: false));
                    }
                }
                catch (FileNotFoundException)
                {
                    // There is no profile to restore on first use.
                }
                catch (Exception error)
                {
                    Program.Log(error.Message);
                    tray.ShowBalloonTip(5000, "Lume", error.Message, Forms.ToolTipIcon.Warning);
                }
            };

            return app.Run();
        }
        finally
        {
            window?.DisconnectFans();
            activation.Unregister(null);

            tray.Visible = false;
        }
    }
}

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

        var savedFans = FanSettings.Load(Playback.Board);

        // Startup is registered system-wide, while both profiles belong to this user.
        if (!interactive && savedFans == null && !LightingStore.HasProfile)
        {
            return 0;
        }

        Directory.CreateDirectory(AppPaths.DataFolder);
        Forms.WindowsFormsSynchronizationContext.AutoInstall = false;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var lightingReady = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);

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

        MainWindow GetWindow()
        {
            if (window == null)
            {
                window = new MainWindow(temperatures, lightingReady.Task);
                window.FanWarning += message => tray.ShowBalloonTip(5000, "Lume · " + T("Fans"), message, Forms.ToolTipIcon.Warning);
                window.LanguageChanged += () =>
                {
                    menu.UpdateLanguage();
                    SavePreferences();
                };
            }

            return window;
        }

        void Open()
        {
            if (app.Dispatcher.HasShutdownStarted)
            {
                return;
            }

            var main = GetWindow();

            if (!main.IsVisible)
            {
                main.Show();
            }

            if (main.WindowState == WindowState.Minimized)
            {
                main.WindowState = WindowState.Normal;
            }

            main.Activate();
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

                if (savedFans != null)
                {
                    GetWindow().RestoreFans(savedFans);
                }

                if (interactive)
                {
                    Open();
                }

                try
                {
                    if (LightingStore.HasProfile && !Playback.IsActive)
                    {
                        var profile = LightingStore.Load();

                        // An animation keeps running after the first confirmed frame.
                        await Task.Run(() => Playback.Run(profile, save: false, () => lightingReady.TrySetResult(null)));
                    }
                }
                catch (Exception error)
                {
                    lightingReady.TrySetResult(error);
                    Program.Log(error.Message);
                    tray.ShowBalloonTip(5000, "Lume", error.Message, Forms.ToolTipIcon.Warning);
                }
                finally
                {
                    lightingReady.TrySetResult(null);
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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace PengingatSholat
{
    public class ReminderApp : ApplicationContext
    {
        private const string DownloadPage =
            "https://github.com/Rafifpermana/prayer-reminder-windows/releases/latest";

        private readonly string settingsPath = Path.Combine(Log.Folder, "pengaturan.txt");
        private readonly Settings settings;
        private readonly KemenagSource source = new KemenagSource();
        private readonly History history = new History();
        private readonly IslandForm island = new IslandForm();
        private readonly TrayIcon tray = new TrayIcon();
        private readonly AdhanPlayer player = new AdhanPlayer();
        private readonly LocationFinder locationFinder;
        private readonly UpdateChecker updateChecker = new UpdateChecker();
        private readonly UpdateDownloader updateDownloader = new UpdateDownloader();
        private readonly Timer timer = new Timer();
        private readonly Timer networkDelay = new Timer { Interval = 2000 };
        private readonly Timer closeDelay = new Timer();
        private readonly Timer installDelay = new Timer { Interval = 1500 };
        private readonly SynchronizationContext uiContext;

        private List<DaySchedule> schedule = new List<DaySchedule>();
        private DateTimeOffset lastLoad = DateTimeOffset.MinValue;
        private bool isLoading;
        private City scheduleCity;
        private bool alreadyAsked;
        private SettingsForm settingsWindow;
        private IslandShape shape;
        private PrayerTime target;
        private DateTimeOffset lastHandled;
        private UpdateStatus updateStatus = new UpdateStatus();
        private Release update;
        private string downloadedFile;
        private bool lastUpdateFailed;

        // Pemasang yang dibuka Program setelah aplikasi ini tertutup, atau null
        public string InstallerPath { get; private set; }

        private City City
        {
            get { return settings.City; }
        }

        private TimeSpan UtcOffset
        {
            get { return City.UtcOffset; }
        }

        private bool IsUpdating
        {
            get { return updateStatus.State != UpdateState.None && !updateStatus.CanStart; }
        }

        public ReminderApp(bool lastUpdateFailed)
        {
            this.lastUpdateFailed = lastUpdateFailed;
            settings = Settings.Load(settingsPath);
            shape = settings.ShowScheduleAtStart ? IslandShape.Schedule : IslandShape.Compact;

            locationFinder = new LocationFinder(settings);
            locationFinder.CityFound += OnCityFound;
            locationFinder.Failed += OnLocationFailed;
            updateChecker.Changed += OnUpdateChanged;
            tray.Clicked += OnTrayClicked;
            tray.CommandSelected += OnCommandSelected;
            island.ButtonClicked += OnButtonClicked;
            player.Finished += OnSoundFinished;
            timer.Tick += OnCheckNeeded;
            closeDelay.Tick += OnCloseDelayPassed;
            networkDelay.Tick += OnNetworkReady;
            installDelay.Tick += OnInstallDelayPassed;

            uiContext = SynchronizationContext.Current;
            NetworkChange.NetworkAddressChanged += OnNetworkChanged;
            SystemEvents.PowerModeChanged += OnCheckNeeded;
            SystemEvents.SessionSwitch += OnCheckNeeded;
            SystemEvents.TimeChanged += OnCheckNeeded;

            lastHandled = history.Load() ?? AdhanRules.InitialLastHandled(DateTimeOffset.Now);
            Refresh();
        }

        private void Refresh()
        {
            DateTimeOffset now = DateTimeOffset.Now;
            ResetScheduleIfCityChanged();
            locationFinder.Check(now);
            CheckForUpdate(now);

            if (!isLoading && PrayerClock.NeedsReload(now, lastLoad, schedule))
            {
                LoadSchedule(now);
            }

            DateTime today = now.ToOffset(UtcOffset).Date;
            List<DaySchedule> fullSchedule = settings.Apply(
                LocalCalculator.FillMissing(
                    schedule,
                    today,
                    City.Latitude,
                    City.Longitude,
                    UtcOffset
                )
            );
            PrayerTime next = PrayerClock.FindNext(now, fullSchedule);

            bool isMuted = settings.IsMuted(now);

            ApplyRules(now, fullSchedule);

            island.UpdateContent(
                new IslandContent
                {
                    Shape = shape,
                    Next = next,
                    Target = target,
                    Now = now,
                    City = City.ShortName,
                    IsAudible = player.IsAudible,
                    AlwaysVisible = settings.AlwaysVisible,
                    MutedUntil = isMuted ? settings.MutedUntil : null,
                }
            );
            tray.SetPrayer(
                next.Prayer,
                PrayerClock.TrayText(next, now) + (isMuted ? " (muted)" : "")
            );
            UpdateTrayMenu();

            TimeSpan interval =
                shape == IslandShape.Soon
                    ? PrayerClock.CountdownDelay(target.Time - now)
                    : PrayerClock.DelayToNextMinute(now);
            timer.Interval = (int)interval.TotalMilliseconds + 50;
            timer.Start();
        }

        private void ApplyRules(DateTimeOffset now, List<DaySchedule> fullSchedule)
        {
            lastHandled = AdhanRules.FixLastHandled(lastHandled, now);
            Decision decision = AdhanRules.Decide(now, lastHandled, fullSchedule, settings);

            if (decision.Shape == IslandShape.Adhan || decision.Shape == IslandShape.Missed)
            {
                lastHandled = decision.Target.Time;
                history.Save(lastHandled);
                Log.Write(PrayerClock.LogText(decision));
            }

            if (!AdhanRules.ShouldStay(shape, target, decision, now))
            {
                SetShape(decision.Shape, decision.Target);
            }

            if (decision.Sound == Sound.Adhan)
            {
                player.Play(decision.Target.Prayer, settings.Volume);
            }
            else if (decision.Sound == Sound.Short)
            {
                player.PlayShortSound();
            }
            else if (decision.Shape == IslandShape.Adhan)
            {
                CloseAfter(60);
            }
        }

        private void SetShape(IslandShape newShape, PrayerTime newTarget)
        {
            shape = newShape;
            target = newTarget;
            closeDelay.Stop();

            if (newShape != IslandShape.Adhan)
            {
                player.Stop();
            }
        }

        private void CloseAfter(int seconds)
        {
            closeDelay.Interval = seconds * 1000;
            closeDelay.Start();
        }

        private void ResetScheduleIfCityChanged()
        {
            if (scheduleCity != City)
            {
                scheduleCity = City;
                schedule = new List<DaySchedule>();
                lastLoad = DateTimeOffset.MinValue;
            }
        }

        private async void LoadSchedule(DateTimeOffset now)
        {
            isLoading = true;
            lastLoad = now;
            City requestedCity = City;
            DateTime today = now.ToOffset(requestedCity.UtcOffset).Date;
            List<DaySchedule> days = await source.FetchAsync(
                requestedCity.Id,
                requestedCity.UtcOffset,
                today
            );
            isLoading = false;

            if (requestedCity != City)
            {
                Refresh();
            }
            else if (days.Count > 0)
            {
                schedule = days;
                Refresh();
            }
        }

        private async void CheckForUpdate(DateTimeOffset now)
        {
            await updateChecker.CheckAsync(now);

            if (!IsUpdating)
            {
                updateDownloader.Clean();
            }
        }

        private async void StartUpdate()
        {
            if (!updateStatus.CanStart)
            {
                return;
            }

            update = updateChecker.Available ?? update;
            SetUpdateState(UpdateState.Downloading);

            try
            {
                downloadedFile = await updateDownloader.DownloadAsync(
                    update,
                    new Progress<int>(ShowProgress)
                );
                SetUpdateState(UpdateState.Installing);
                installDelay.Start();
            }
            catch (Exception e)
            {
                Log.Write("Pembaruan gagal diunduh: " + e.Message);
                SetUpdateState(UpdateState.Failed);
            }
        }

        private void ShowProgress(int percent)
        {
            if (updateStatus.State == UpdateState.Downloading)
            {
                SetUpdateState(UpdateState.Downloading, percent);
            }
        }

        private void SetUpdateState(UpdateState state, int percent = 0)
        {
            updateStatus = new UpdateStatus
            {
                State = state,
                Version = update?.Version,
                Percent = percent,
            };
            settingsWindow?.ShowUpdate(updateStatus);
            UpdateTrayMenu();
        }

        private void UpdateTrayMenu()
        {
            tray.UpdateMenu(
                settings.IsMuted(DateTimeOffset.Now),
                settings.AlwaysVisible,
                updateStatus
            );
        }

        private static void OpenDownloadPage()
        {
            try
            {
                Process.Start(DownloadPage);
            }
            catch (Exception e)
            {
                Log.Write("Halaman unduhan gagal dibuka: " + e.Message);
            }
        }

        private void SwitchTo(IslandShape newShape)
        {
            SetShape(newShape, target);
            Refresh();
        }

        private void TestAdhan()
        {
            SetShape(
                IslandShape.Adhan,
                new PrayerTime
                {
                    Prayer = Prayer.Maghrib,
                    Time = DateTimeOffset.Now.ToOffset(UtcOffset),
                }
            );
            player.Play(Prayer.Maghrib, settings.Volume);
            Refresh();
        }

        private void MuteUntil(DateTimeOffset? until)
        {
            settings.MutedUntil = until;
            settings.Save(settingsPath);
            player.SetMuted(until != null);
            Refresh();
        }

        private void OnCommandSelected(object sender, TrayCommand command)
        {
            DateTimeOffset now = DateTimeOffset.Now.ToOffset(UtcOffset);

            switch (command)
            {
                case TrayCommand.OpenSchedule:
                    SwitchTo(IslandShape.Schedule);
                    break;
                case TrayCommand.TestAdhan:
                    TestAdhan();
                    break;
                case TrayCommand.MuteOneHour:
                    MuteUntil(now.AddHours(1));
                    break;
                case TrayCommand.MuteTwoHours:
                    MuteUntil(now.AddHours(2));
                    break;
                case TrayCommand.MuteUntilTomorrow:
                    MuteUntil(new DateTimeOffset(now.Date.AddDays(1), UtcOffset));
                    break;
                case TrayCommand.Unmute:
                    MuteUntil(null);
                    break;
                case TrayCommand.AlwaysVisible:
                    settings.AlwaysVisible = !settings.AlwaysVisible;
                    settingsWindow?.RefreshValues();
                    settings.Save(settingsPath);
                    Refresh();
                    break;
                case TrayCommand.OpenSettings:
                    OpenSettings();
                    break;
                case TrayCommand.Update:
                    OpenSettings();
                    StartUpdate();
                    break;
                case TrayCommand.Exit:
                    ExitThread();
                    break;
            }
        }

        private void OpenSettings()
        {
            if (settingsWindow == null)
            {
                settingsWindow = new SettingsForm(settings, new AutoStart());
                settingsWindow.Changed += OnSettingsChanged;
                settingsWindow.TestClicked += (s, e) => TestAdhan();
                settingsWindow.UpdateClicked += (s, e) => StartUpdate();
                settingsWindow.DownloadPageClicked += (s, e) => OpenDownloadPage();
                settingsWindow.FormClosed += (s, e) => settingsWindow = null;
                settingsWindow.ShowUpdate(updateStatus);
                settingsWindow.Show();
            }

            settingsWindow.WindowState = FormWindowState.Normal;
            settingsWindow.Activate();
        }

        private void OnSettingsChanged(object sender, EventArgs e)
        {
            settings.Save(settingsPath);
            player.SetVolume(settings.Volume);
            Refresh();
        }

        private void OnSoundFinished(object sender, EventArgs e)
        {
            CloseAfter(10);
            Refresh();
        }

        private void OnCloseDelayPassed(object sender, EventArgs e)
        {
            SwitchTo(IslandShape.Compact);
        }

        private void OnButtonClicked(object sender, IslandButton button)
        {
            SwitchTo(button == IslandButton.Open ? IslandShape.Schedule : IslandShape.Compact);

            if (button == IslandButton.Settings)
            {
                OpenSettings();
            }
        }

        private void OnTrayClicked(object sender, EventArgs e)
        {
            bool isLarge = shape == IslandShape.Schedule || shape == IslandShape.Adhan;
            SwitchTo(isLarge ? IslandShape.Compact : IslandShape.Schedule);
        }

        private void OnCheckNeeded(object sender, EventArgs e)
        {
            Refresh();
        }

        private void OnCityFound(object sender, EventArgs e)
        {
            settings.Save(settingsPath);
            settingsWindow?.RefreshValues();
            Refresh();
        }

        private void OnUpdateChanged(object sender, EventArgs e)
        {
            if (IsUpdating)
            {
                return;
            }

            update = updateChecker.Available;

            if (update != null && lastUpdateFailed)
            {
                lastUpdateFailed = false;
                SetUpdateState(UpdateState.Failed);
                OpenSettings();
            }
            else
            {
                SetUpdateState(update == null ? UpdateState.None : UpdateState.Available);
            }
        }

        // Azan yang sedang berbunyi tidak dipotong. Dicoba lagi sampai selesai
        private void OnInstallDelayPassed(object sender, EventArgs e)
        {
            if (shape == IslandShape.Adhan)
            {
                SetUpdateState(UpdateState.AfterAdhan);
            }
            else
            {
                InstallerPath = downloadedFile;
                ExitThread();
            }
        }

        private void OnLocationFailed(object sender, EventArgs e)
        {
            if (!settings.IsCityKnown && !alreadyAsked)
            {
                alreadyAsked = true;
                OpenSettings();
            }
        }

        private void OnNetworkChanged(object sender, EventArgs e)
        {
            uiContext.Post(_ => StartNetworkDelay(), null);
        }

        private void StartNetworkDelay()
        {
            networkDelay.Stop();
            locationFinder.CheckAgain();
            updateChecker.Retry();
            networkDelay.Start();
        }

        private void OnNetworkReady(object sender, EventArgs e)
        {
            networkDelay.Stop();
            lastLoad = DateTimeOffset.MinValue;
            Refresh();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
                SystemEvents.PowerModeChanged -= OnCheckNeeded;
                SystemEvents.SessionSwitch -= OnCheckNeeded;
                SystemEvents.TimeChanged -= OnCheckNeeded;
                networkDelay.Dispose();
                closeDelay.Dispose();
                installDelay.Dispose();
                locationFinder.Dispose();
                settingsWindow?.Dispose();
                player.Dispose();
                timer.Dispose();
                tray.Dispose();
                island.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

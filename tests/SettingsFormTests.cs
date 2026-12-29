using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;
using Xunit;

namespace PengingatSholat.Tests
{
    public class SettingsFormTests : IDisposable
    {
        private const string Program = @"C:\Folder Uji\PengingatSholat.exe";

        private readonly string keyPath = @"Software\PengingatSholatUji-" + Guid.NewGuid();
        private readonly Settings settings = new Settings();
        private readonly AutoStart autoStart;
        private readonly SettingsForm window;
        private int changeCount;

        public SettingsFormTests()
        {
            autoStart = new AutoStart(keyPath, Program);
            window = new SettingsForm(settings, autoStart);
            window.Changed += (s, e) => changeCount++;
        }

        public void Dispose()
        {
            window.Dispose();
            Registry.CurrentUser.DeleteSubKeyTree(keyPath, false);
        }

        [Fact]
        public void AutoStart_CanBeTurnedOnAndOff()
        {
            Assert.False(autoStart.IsEnabled);

            autoStart.SetEnabled(true);
            Assert.True(autoStart.IsEnabled);
            Assert.False(new AutoStart(keyPath, @"C:\Lain\PengingatSholat.exe").IsEnabled);

            autoStart.SetEnabled(false);
            Assert.False(autoStart.IsEnabled);
        }

        [Fact]
        public void AutoStart_PathIsQuoted()
        {
            autoStart.SetEnabled(true);

            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(keyPath))
            {
                Assert.Equal("\"" + Program + "\"", key.GetValue("PengingatSholat"));
            }
        }

        [Theory]
        [InlineData(0, 1, 1)]
        [InlineData(10, 1, 10)]
        [InlineData(-10, -1, -10)]
        public void ChangeAdjustment_AtMostTenMinutes(int initial, int change, int expected)
        {
            settings.Adjustment[Prayer.Maghrib] = initial;

            settings.ChangeAdjustment(Prayer.Maghrib, change);

            Assert.Equal(expected, settings.Adjustment[Prayer.Maghrib]);
        }

        [Fact]
        public void Open_ShowsSettingsWithoutChanges()
        {
            Assert.True(Find<RadioButton>("Isya Adhan").Checked);
            Assert.True(Find<CheckBox>("Always show on screen").Checked);
            Assert.False(Find<CheckBox>("Show schedule at startup").Checked);
            Assert.False(Find<CheckBox>("Start with Windows").Checked);
            Assert.Equal(80, Find<TrackBar>("Adhan volume").Value);
            Assert.Equal(0, changeCount);
        }

        [Fact]
        public void ModeOption_ChangesOnlyThatPrayer()
        {
            Find<RadioButton>("Dzuhur Silent").Checked = true;

            Assert.Equal(PrayerMode.Silent, settings.Mode[Prayer.Dzuhur]);
            Assert.Equal(PrayerMode.Adhan, settings.Mode[Prayer.Ashar]);
            Assert.False(Find<RadioButton>("Dzuhur Adhan").Checked);
            Assert.Equal(1, changeCount);
        }

        [Fact]
        public void VolumeAndCheckBox_ChangeSettingsDirectly()
        {
            Find<TrackBar>("Adhan volume").Value = 35;
            Find<CheckBox>("Remind me 10 minutes before").Checked = false;
            Find<CheckBox>("Start with Windows").Checked = true;

            Assert.Equal(35, settings.Volume);
            Assert.False(settings.RemindBefore);
            Assert.True(autoStart.IsEnabled);
            Assert.Equal(3, changeCount);
        }

        [Fact]
        public void RefreshValues_FollowsTrayChanges()
        {
            settings.AlwaysVisible = false;

            window.RefreshValues();

            Assert.False(Find<CheckBox>("Always show on screen").Checked);
            Assert.Equal(0, changeCount);
        }

        [Fact]
        public void Footer_ShowsInstalledVersion()
        {
            string version = "Version " + UpdateChecker.CurrentVersion;

            Assert.Single(AllControls(window).OfType<Label>(), x => x.Text == version);
        }

        [Fact]
        public void Update_NoNewVersion_IsHidden()
        {
            Assert.Equal("", Find<LinkLabel>("Update status").Text);
            Assert.False(IsShown(FindButton("Update")));
        }

        [Theory]
        [InlineData(UpdateState.Available, "Version 1.1.0 is available", "Update", true)]
        [InlineData(UpdateState.Downloading, "Downloading version 1.1.0, 60%", "Update", false)]
        [InlineData(
            UpdateState.AfterAdhan,
            "Downloaded. It will install after the adhan.",
            "Update",
            false
        )]
        [InlineData(
            UpdateState.Installing,
            "Installing. The app will close and reopen.",
            "Update",
            false
        )]
        [InlineData(UpdateState.Failed, "The update failed. Get it from GitHub", "Try again", true)]
        public void Update_ShowsEachState(
            UpdateState state,
            string text,
            string buttonText,
            bool canClick
        )
        {
            window.ShowUpdate(Status(state));

            LinkLabel label = Find<LinkLabel>("Update status");
            Button button = FindButton(buttonText);
            Assert.Equal(text, label.Text);
            Assert.True(label.GetPreferredSize(Size.Empty).Width <= label.Width);
            Assert.True(button.GetPreferredSize(Size.Empty).Width <= button.Width);
            Assert.Equal(canClick, button.Enabled);
            Assert.True(IsShown(button));
            Assert.Equal(0, changeCount);
        }

        [Fact]
        public void Update_OnlyFailureHasLink()
        {
            LinkLabel label = Find<LinkLabel>("Update status");

            window.ShowUpdate(Status(UpdateState.Failed));
            Assert.Equal(
                "Get it from GitHub",
                label.Text.Substring(label.LinkArea.Start, label.LinkArea.Length)
            );

            window.ShowUpdate(Status(UpdateState.Available));
            Assert.Equal(0, label.LinkArea.Length);
        }

        [Fact]
        public void UpdateButton_TellsTheApp()
        {
            int clickCount = 0;
            window.UpdateClicked += (s, e) => clickCount++;
            window.ShowUpdate(Status(UpdateState.Available));

            FindButton("Update").AccessibilityObject.DoDefaultAction();

            Assert.Equal(1, clickCount);
        }

        [Fact]
        public void SetVolume_WorksWhilePlaying()
        {
            using (SoundSource source = new SoundSource(AdhanPlayer.FilePath(Prayer.Isya), 80))
            {
                float[] samples = new float[
                    source.WaveFormat.SampleRate * source.WaveFormat.Channels * 5
                ];
                source.SetVolume(0);
                source.Read(samples, 0, samples.Length);
                Assert.Equal(0f, samples.Max());

                source.IsMuted = true;
                source.SetVolume(100);
                source.Read(samples, 0, samples.Length);
                Assert.Equal(0f, samples.Max());

                source.IsMuted = false;
                source.Read(samples, 0, samples.Length);
                Assert.True(samples.Max() > 0.05f);
            }
        }

        [Fact]
        public void SettingsButton_IsInScheduleShape()
        {
            Assert.Equal(
                IslandButton.Settings,
                IslandLayout.ButtonAt(IslandShape.Schedule, new PointF(392, 272))
            );
            Assert.Equal(
                IslandButton.Close,
                IslandLayout.ButtonAt(IslandShape.Schedule, new PointF(494, 272))
            );
            Assert.False(IslandLayout.Settings.IntersectsWith(IslandLayout.Close));
        }

        private static UpdateStatus Status(UpdateState state)
        {
            return new UpdateStatus
            {
                State = state,
                Version = new Version(1, 1, 0),
                Percent = 60,
            };
        }

        // Visible selalu false selama jendelanya belum dibuka, jadi tandanya dibaca langsung
        private static bool IsShown(Control control)
        {
            MethodInfo getState = typeof(Control).GetMethod(
                "GetState",
                BindingFlags.Instance | BindingFlags.NonPublic
            );

            return (bool)getState.Invoke(control, new object[] { 2 });
        }

        private Button FindButton(string text)
        {
            return AllControls(window).OfType<Button>().Single(x => x.Text == text);
        }

        private T Find<T>(string name)
            where T : Control
        {
            return AllControls(window).OfType<T>().Single(x => x.AccessibleName == name);
        }

        private static Control[] AllControls(Control parent)
        {
            return parent
                .Controls.Cast<Control>()
                .SelectMany(x => AllControls(x).Concat(new[] { x }))
                .ToArray();
        }
    }
}

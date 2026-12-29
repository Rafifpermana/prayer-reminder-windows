using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Xunit;

namespace PengingatSholat.Tests
{
    public class TrayIconTests : IDisposable
    {
        private readonly TrayIcon tray = new TrayIcon();

        public void Dispose()
        {
            tray.Dispose();
        }

        [Fact]
        public void Menu_NoNewVersion_StartsWithSchedule()
        {
            tray.UpdateMenu(false, true, Status(UpdateState.None));

            Assert.Equal("Today's schedule", VisibleItems().First().Text);
        }

        [Fact]
        public void Menu_NewVersion_IsFirstAndClickable()
        {
            List<TrayCommand> commands = new List<TrayCommand>();
            tray.CommandSelected += (s, command) => commands.Add(command);

            tray.UpdateMenu(false, true, Status(UpdateState.Available));
            ToolStripItem first = VisibleItems().First();
            first.PerformClick();

            Assert.Equal("Update to version 1.1.0", first.Text);
            Assert.True(VisibleItems().ElementAt(1) is ToolStripSeparator);
            Assert.Equal(new[] { TrayCommand.Update }, commands);
        }

        [Theory]
        [InlineData(UpdateState.Downloading, false)]
        [InlineData(UpdateState.AfterAdhan, false)]
        [InlineData(UpdateState.Installing, false)]
        [InlineData(UpdateState.Failed, true)]
        public void Menu_Update_CannotBeStartedTwice(UpdateState state, bool canClick)
        {
            tray.UpdateMenu(false, true, Status(state));

            Assert.Equal(canClick, VisibleItems().First().Enabled);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Menu_Unmute_OnlyWhileMuted(bool isMuted)
        {
            tray.UpdateMenu(isMuted, true, Status(UpdateState.None));

            Assert.Equal(isMuted, VisibleItems().Any(item => item.Text == "Unmute"));
        }

        private static UpdateStatus Status(UpdateState state)
        {
            return new UpdateStatus { State = state, Version = new Version(1, 1, 0) };
        }

        private IEnumerable<ToolStripItem> VisibleItems()
        {
            return tray.Menu.Items.Cast<ToolStripItem>().Where(item => item.Available);
        }
    }
}

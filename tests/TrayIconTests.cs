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
            tray.UpdateMenu(false, true, null);

            Assert.Equal("Today's schedule", VisibleItems().First().Text);
        }

        [Fact]
        public void Menu_NewVersion_IsFirstAndClickable()
        {
            List<TrayCommand> commands = new List<TrayCommand>();
            tray.CommandSelected += (s, command) => commands.Add(command);

            tray.UpdateMenu(false, true, new Version(1, 2, 0));
            ToolStripItem first = VisibleItems().First();
            first.PerformClick();

            Assert.Equal("Get version 1.2.0", first.Text);
            Assert.True(VisibleItems().ElementAt(1) is ToolStripSeparator);
            Assert.Equal(new[] { TrayCommand.GetUpdate }, commands);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Menu_Unmute_OnlyWhileMuted(bool isMuted)
        {
            tray.UpdateMenu(isMuted, true, null);

            Assert.Equal(isMuted, VisibleItems().Any(item => item.Text == "Unmute"));
        }

        private IEnumerable<ToolStripItem> VisibleItems()
        {
            return tray.Menu.Items.Cast<ToolStripItem>().Where(item => item.Available);
        }
    }
}

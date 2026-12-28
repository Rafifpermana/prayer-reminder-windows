using System;
using System.Drawing;
using Xunit;

namespace PengingatSholat.Tests
{
    public class ScheduleImageTests
    {
        private static readonly Rectangle HijriArea = new Rectangle(332, 76, 200, 18);
        private static readonly Rectangle ImsakArea = new Rectangle(28, 239, 100, 14);

        [Fact]
        public void Schedule_ShowsHijriDateAndImsak()
        {
            using (Bitmap image = Draw("5 Ramadan 1448", true))
            {
                Assert.True(HasInk(image, HijriArea));
                Assert.True(HasInk(image, ImsakArea));
            }
        }

        [Fact]
        public void Schedule_OutsideRamadan_HasNoImsak()
        {
            using (Bitmap image = Draw("19 Rajab 1448", false))
            {
                Assert.True(HasInk(image, HijriArea));
                Assert.False(HasInk(image, ImsakArea));
            }
        }

        [Fact]
        public void Schedule_UnknownHijriDate_IsLeftEmpty()
        {
            using (Bitmap image = Draw(null, false))
            {
                Assert.False(HasInk(image, HijriArea));
            }
        }

        private static Bitmap Draw(string hijriText, bool showImsak)
        {
            DaySchedule day = new DaySchedule
            {
                Date = new DateTime(2027, 2, 12),
                UtcOffset = TimeSpan.FromHours(7),
                Imsak = new TimeSpan(4, 30, 0),
                Subuh = new TimeSpan(4, 40, 0),
                Sunrise = new TimeSpan(5, 56, 0),
                Dzuhur = new TimeSpan(12, 10, 0),
                Ashar = new TimeSpan(15, 25, 0),
                Maghrib = new TimeSpan(18, 20, 0),
                Isya = new TimeSpan(19, 30, 0),
            };
            PrayerTime maghrib = new PrayerTime
            {
                Prayer = Prayer.Maghrib,
                Time = day.TimeOf(Prayer.Maghrib),
                Day = day,
            };

            return IslandPainter.DrawContent(
                new IslandContent
                {
                    Shape = IslandShape.Schedule,
                    Next = maghrib,
                    Now = maghrib.Time.AddMinutes(-80),
                    City = "Jakarta",
                    HijriText = hijriText,
                    ShowImsak = showImsak,
                },
                1
            );
        }

        private static bool HasInk(Bitmap image, Rectangle area)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                for (int y = area.Top; y < area.Bottom; y++)
                {
                    if (image.GetPixel(x, y).A > 60)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}

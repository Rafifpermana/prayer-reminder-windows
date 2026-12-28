using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace PengingatSholat.Tests
{
    public class ImsakTests
    {
        private static readonly TimeSpan Wib = TimeSpan.FromHours(7);

        // 12 Februari 2027 bertepatan dengan 5 Ramadan 1448
        private static readonly List<DaySchedule> Schedule = new List<DaySchedule>
        {
            CreateDay(new DateTime(2027, 2, 11)),
            CreateDay(new DateTime(2027, 2, 12)),
        };

        [Fact]
        public void Kemenag_ProvidesImsak()
        {
            string sample = File.ReadAllText("Samples/jakarta-2027-01.json");

            Assert.Equal(new TimeSpan(4, 9, 0), KemenagSource.Parse(sample, 2027, 1, Wib)[0].Imsak);
        }

        [Theory]
        [InlineData("")]
        [InlineData("\"imsak\":\"\",")]
        public void Kemenag_WithoutImsak_UsesTenMinutesBeforeSubuh(string replacement)
        {
            string sample = File.ReadAllText("Samples/jakarta-2027-01.json");
            string changed = sample.Replace("\"imsak\":\"04:09\",", replacement);
            Assert.NotEqual(sample, changed);

            DaySchedule day = KemenagSource.Parse(changed, 2027, 1, Wib)[0];

            Assert.Equal(new TimeSpan(4, 19, 0), day.Subuh);
            Assert.Equal(new TimeSpan(4, 9, 0), day.Imsak);
        }

        [Fact]
        public void LocalCalculation_ImsakIsTenMinutesBeforeSubuh()
        {
            DaySchedule day = LocalCalculator.Calculate(
                new DateTime(2027, 2, 12),
                -6.2,
                106.8,
                Wib
            );

            Assert.Equal(day.Subuh - TimeSpan.FromMinutes(10), day.Imsak);
        }

        [Fact]
        public void Apply_ImsakFollowsSubuhAdjustment()
        {
            Settings settings = new Settings();
            settings.Adjustment[Prayer.Subuh] = 3;

            DaySchedule day = settings.Apply(Schedule)[1];

            Assert.Equal(new TimeSpan(4, 33, 0), day.Imsak);
            Assert.Equal(At("12 04:33:00"), day.ImsakTime);
        }

        [Theory]
        [InlineData(true, 0, "2027-02-12", true)]
        [InlineData(false, 0, "2027-02-12", false)]
        [InlineData(true, 0, "2027-01-15", false)]
        [InlineData(true, 1, "2027-02-07", true)]
        [InlineData(true, 0, "2099-01-01", false)]
        public void ShowsImsak_OnlyInRamadan(bool show, int adjustment, string date, bool expected)
        {
            Settings settings = new Settings { ShowImsak = show, HijriAdjustment = adjustment };

            Assert.Equal(expected, settings.ShowsImsak(CreateDay(DateTime.Parse(date))));
        }

        [Theory]
        [InlineData("12 04:19:59", IslandShape.Compact, "Subuh", Sound.None)]
        [InlineData("12 04:20:00", IslandShape.Soon, "Imsak", Sound.None)]
        [InlineData("12 04:29:59", IslandShape.Soon, "Imsak", Sound.None)]
        [InlineData("12 04:30:00", IslandShape.Soon, "Subuh", Sound.None)]
        [InlineData("12 04:40:00", IslandShape.Adhan, "Subuh", Sound.Adhan)]
        public void Decide_ImsakCountdownThenSubuh(
            string now,
            IslandShape shape,
            string name,
            Sound sound
        )
        {
            Decision result = Decide(now, new Settings());

            Assert.Equal(shape, result.Shape);
            Assert.Equal(name, result.Target.Name);
            Assert.Equal(sound, result.Sound);
        }

        [Fact]
        public void Decide_ImsakCountdown_EndsAtImsak()
        {
            Assert.Equal(At("12 04:30:00"), Decide("12 04:25:00", new Settings()).Target.Time);
        }

        [Fact]
        public void Decide_ImsakTurnedOff_NoCountdown()
        {
            Settings withoutImsak = new Settings { ShowImsak = false };
            Settings withoutReminder = new Settings { RemindBefore = false };

            Assert.Equal(IslandShape.Compact, Decide("12 04:25:00", withoutImsak).Shape);
            Assert.Equal(IslandShape.Compact, Decide("12 04:25:00", withoutReminder).Shape);
        }

        [Fact]
        public void Decide_SubuhOff_ImsakStillAppears()
        {
            Settings settings = new Settings();
            settings.Mode[Prayer.Subuh] = PrayerMode.Off;

            Assert.Equal("Imsak", Decide("12 04:25:00", settings).Target.Name);
            Assert.Equal(IslandShape.Soon, Decide("12 04:25:00", settings).Shape);
            Assert.Equal(IslandShape.Compact, Decide("12 04:35:00", settings).Shape);
        }

        [Fact]
        public void Decide_WakesUpBeforeImsak_ImsakBeatsMissedIsya()
        {
            Settings settings = new Settings();
            DateTimeOffset maghrib = At("11 18:20:00");

            Decision before = AdhanRules.Decide(At("12 04:10:00"), maghrib, Schedule, settings);
            Decision near = AdhanRules.Decide(At("12 04:25:00"), maghrib, Schedule, settings);

            Assert.Equal(IslandShape.Missed, before.Shape);
            Assert.Equal(IslandShape.Soon, near.Shape);
            Assert.Equal("Imsak", near.Target.Name);
        }

        private static Decision Decide(string now, Settings settings)
        {
            return AdhanRules.Decide(At(now), At("11 19:30:00"), Schedule, settings);
        }

        private static DateTimeOffset At(string dayAndTime)
        {
            string[] parts = dayAndTime.Split(' ');
            DateTime date = new DateTime(2027, 2, int.Parse(parts[0]));

            return new DateTimeOffset(date + TimeSpan.Parse(parts[1]), Wib);
        }

        private static DaySchedule CreateDay(DateTime date)
        {
            return new DaySchedule
            {
                Date = date,
                UtcOffset = Wib,
                Imsak = new TimeSpan(4, 30, 0),
                Subuh = new TimeSpan(4, 40, 0),
                Sunrise = new TimeSpan(5, 56, 0),
                Dzuhur = new TimeSpan(12, 10, 0),
                Ashar = new TimeSpan(15, 25, 0),
                Maghrib = new TimeSpan(18, 20, 0),
                Isya = new TimeSpan(19, 30, 0),
            };
        }
    }
}

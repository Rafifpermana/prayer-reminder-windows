using System;
using Xunit;

namespace PengingatSholat.Tests
{
    public class HijriDateTests
    {
        [Theory]
        [InlineData("2027-02-12", 0, "5 Ramadan 1448")]
        [InlineData("2027-02-12", -1, "4 Ramadan 1448")]
        [InlineData("2027-02-12", 1, "6 Ramadan 1448")]
        public void ToString_FollowsAdjustment(string date, int adjustment, string expected)
        {
            Assert.Equal(expected, HijriDate.From(DateTime.Parse(date), adjustment).ToString());
        }

        [Theory]
        [InlineData("2027-02-07", 0, false)]
        [InlineData("2027-02-08", 0, true)]
        [InlineData("2027-03-09", 0, true)]
        [InlineData("2027-03-10", 0, false)]
        [InlineData("2027-03-09", 1, false)]
        [InlineData("2027-02-08", -1, false)]
        [InlineData("2027-02-07", 1, true)]
        public void IsRamadan_FollowsAdjustment(string date, int adjustment, bool expected)
        {
            Assert.Equal(expected, HijriDate.From(DateTime.Parse(date), adjustment).IsRamadan);
        }

        // Jam laptop bisa salah jauh. Itu tidak boleh menghentikan aplikasi
        [Theory]
        [InlineData("1800-01-01")]
        [InlineData("2025-06-26")]
        [InlineData("2099-01-01")]
        public void From_OutsideList_IsNull(string date)
        {
            Assert.Null(HijriDate.From(DateTime.Parse(date), 0));
        }

        // Awal bulan menurut kalender Kemenag 2026 dan 2027
        [Theory]
        [InlineData("2026-01-20", "1 Shaban 1447")]
        [InlineData("2026-02-19", "1 Ramadan 1447")]
        [InlineData("2026-03-21", "1 Shawwal 1447")]
        [InlineData("2026-04-19", "1 Dhul Qadah 1447")]
        [InlineData("2026-05-18", "1 Dhul Hijjah 1447")]
        [InlineData("2026-06-16", "1 Muharram 1448")]
        [InlineData("2026-07-16", "1 Safar 1448")]
        [InlineData("2026-08-14", "1 Rabi al-Awwal 1448")]
        [InlineData("2026-09-13", "1 Rabi al-Thani 1448")]
        [InlineData("2026-10-12", "1 Jumada al-Ula 1448")]
        [InlineData("2026-11-11", "1 Jumada al-Thani 1448")]
        [InlineData("2026-12-10", "1 Rajab 1448")]
        [InlineData("2027-01-09", "1 Shaban 1448")]
        [InlineData("2027-02-08", "1 Ramadan 1448")]
        [InlineData("2027-03-10", "1 Shawwal 1448")]
        [InlineData("2027-04-08", "1 Dhul Qadah 1448")]
        [InlineData("2027-05-08", "1 Dhul Hijjah 1448")]
        [InlineData("2027-06-06", "1 Muharram 1449")]
        [InlineData("2027-07-06", "1 Safar 1449")]
        [InlineData("2027-08-04", "1 Rabi al-Awwal 1449")]
        [InlineData("2027-09-02", "1 Rabi al-Thani 1449")]
        [InlineData("2027-10-02", "1 Jumada al-Ula 1449")]
        [InlineData("2027-10-31", "1 Jumada al-Thani 1449")]
        [InlineData("2027-11-30", "1 Rajab 1449")]
        [InlineData("2027-12-29", "1 Shaban 1449")]
        public void From_MatchesKemenagCalendar(string date, string expected)
        {
            Assert.Equal(expected, HijriDate.From(DateTime.Parse(date), 0).ToString());
        }

        [Fact]
        public void List_EveryMonthHas29Or30Days()
        {
            HijriDate previous = HijriDate.From(new DateTime(2025, 6, 27), 0);

            for (
                DateTime date = new DateTime(2025, 6, 28);
                date < new DateTime(2053, 7, 17);
                date = date.AddDays(1)
            )
            {
                HijriDate current = HijriDate.From(date, 0);

                if (current.Day == 1)
                {
                    Assert.InRange(previous.Day, 29, 30);
                    Assert.Equal(previous.Month % 12 + 1, current.Month);
                }
                else
                {
                    Assert.Equal(previous.Day + 1, current.Day);
                    Assert.Equal(previous.Month, current.Month);
                }

                previous = current;
            }

            Assert.Equal(1475, previous.Year);
        }
    }
}

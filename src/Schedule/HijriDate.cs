using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace PengingatSholat
{
    public class HijriDate
    {
        private static readonly string[] MonthNames =
        {
            "Muharram",
            "Safar",
            "Rabi al-Awwal",
            "Rabi al-Thani",
            "Jumada al-Ula",
            "Jumada al-Thani",
            "Rajab",
            "Shaban",
            "Ramadan",
            "Shawwal",
            "Dhul Qadah",
            "Dhul Hijjah",
        };

        // Awal tiap bulan menurut kriteria MABIMS yang dipakai Kemenag.
        // Kalender bawaan Windows mengikuti Arab Saudi, jadi sering berbeda satu hari
        private static readonly IReadOnlyList<HijriMonth> Months = ReadMonths();

        public int Day { get; private set; }
        public int Month { get; private set; }
        public int Year { get; private set; }

        public bool IsRamadan
        {
            get { return Month == 9; }
        }

        // Hasilnya null kalau tanggalnya di luar daftar (Juni 2025 sampai Juli 2053)
        public static HijriDate From(DateTime date, int adjustment)
        {
            DateTime shifted = date.Date.AddDays(adjustment);

            for (int i = 0; i < Months.Count - 1; i++)
            {
                if (shifted >= Months[i].Start && shifted < Months[i + 1].Start)
                {
                    return new HijriDate
                    {
                        Day = (shifted - Months[i].Start).Days + 1,
                        Month = Months[i].Month,
                        Year = Months[i].Year,
                    };
                }
            }

            return null;
        }

        public override string ToString()
        {
            return Day + " " + MonthNames[Month - 1] + " " + Year;
        }

        private static List<HijriMonth> ReadMonths()
        {
            List<HijriMonth> result = new List<HijriMonth>();

            using (
                Stream stream = typeof(HijriDate).Assembly.GetManifestResourceStream(
                    "hijri-months.txt"
                )
            )
            using (StreamReader reader = new StreamReader(stream))
            {
                while (!reader.EndOfStream)
                {
                    // Contoh baris: 1448-09 2027-02-08
                    string line = reader.ReadLine();

                    result.Add(
                        new HijriMonth
                        {
                            Year = int.Parse(line.Substring(0, 4)),
                            Month = int.Parse(line.Substring(5, 2)),
                            Start = DateTime.ParseExact(
                                line.Substring(8),
                                "yyyy-MM-dd",
                                CultureInfo.InvariantCulture
                            ),
                        }
                    );
                }
            }

            return result;
        }

        private class HijriMonth
        {
            public int Year { get; set; }
            public int Month { get; set; }
            public DateTime Start { get; set; }
        }
    }
}

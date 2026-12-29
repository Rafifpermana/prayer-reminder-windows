using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PengingatSholat
{
    // Satu versi yang siap diunduh dari GitHub
    public class Release
    {
        public Version Version { get; set; }
        public string Url { get; set; }
        public string Sha256 { get; set; }
    }

    public class UpdateChecker
    {
        private const string ServiceUrl =
            "https://api.github.com/repos/Rafifpermana/prayer-reminder-windows/releases/latest";
        private const string FileName = "PrayerReminder-Setup.exe";
        private static readonly TimeSpan NormalInterval = TimeSpan.FromHours(24);
        private static readonly TimeSpan RetryInterval = TimeSpan.FromHours(1);
        private static readonly HttpClient Http = CreateClient();

        private readonly Func<string, Task<string>> download;
        private readonly Version current;
        private DateTimeOffset lastCheck = DateTimeOffset.MinValue;
        private TimeSpan interval = RetryInterval;
        private bool isChecking;

        public event EventHandler Changed;

        public static Version CurrentVersion
        {
            get { return Normalize(typeof(UpdateChecker).Assembly.GetName().Version); }
        }

        // Versi yang lebih baru dari yang terpasang, atau null kalau tidak ada
        public Release Available { get; private set; }

        public UpdateChecker()
            : this(Http.GetStringAsync, CurrentVersion) { }

        public UpdateChecker(Func<string, Task<string>> download, Version current)
        {
            this.download = download;
            this.current = current;
        }

        public async Task CheckAsync(DateTimeOffset now)
        {
            if (isChecking || (now - lastCheck).Duration() < interval)
            {
                return;
            }

            isChecking = true;
            lastCheck = now;

            try
            {
                Release latest = Parse(await download(ServiceUrl));
                interval = NormalInterval;
                SetAvailable(latest.Version > current ? latest : null);
            }
            catch (Exception e)
            {
                interval = RetryInterval;
                Log.Write("Gagal mengecek versi baru: " + e.Message);
            }

            isChecking = false;
        }

        // Dipanggil saat internet tersambung. Hanya berguna kalau pengecekan terakhir gagal
        public void Retry()
        {
            if (interval == RetryInterval)
            {
                lastCheck = DateTimeOffset.MinValue;
            }
        }

        public static Release Parse(string json)
        {
            ReleaseData data = Deserialize(json);
            AssetData file = data?.Assets?.FirstOrDefault(x => x.Name == FileName);

            if (!Version.TryParse((data?.Tag ?? "").TrimStart('v'), out Version version))
            {
                throw new FormatException("Nomor versi tidak dikenali: " + data?.Tag);
            }

            if (file?.Url == null || !file.Url.StartsWith("https://github.com/"))
            {
                throw new FormatException("Berkas pemasang tidak ada di GitHub");
            }

            Match digest = Regex.Match(file.Digest ?? "", "^sha256:([0-9a-f]{64})$");

            if (!digest.Success)
            {
                throw new FormatException("Sidik jari berkas pemasang tidak ada");
            }

            return new Release
            {
                Version = Normalize(version),
                Url = file.Url,
                Sha256 = digest.Groups[1].Value,
            };
        }

        private void SetAvailable(Release release)
        {
            bool isSame = release?.Version == Available?.Version;
            Available = release;

            if (isSame)
            {
                return;
            }

            Log.Write(
                release == null ? "Versi baru ditarik" : "Versi baru tersedia: " + release.Version
            );
            Changed?.Invoke(this, EventArgs.Empty);
        }

        // 1.2, 1.2.0, dan 1.2.0.0 dianggap sama
        private static Version Normalize(Version version)
        {
            return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
        }

        private static HttpClient CreateClient()
        {
            HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

            // GitHub menolak permintaan tanpa nama aplikasi
            client.DefaultRequestHeaders.UserAgent.ParseAdd("PrayerReminder");

            return client;
        }

        private static ReleaseData Deserialize(string json)
        {
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(
                typeof(ReleaseData)
            );

            using (MemoryStream stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                try
                {
                    return (ReleaseData)serializer.ReadObject(stream);
                }
                catch (SerializationException e)
                {
                    throw new FormatException("Balasan bukan JSON", e);
                }
            }
        }

        [DataContract]
        private class ReleaseData
        {
            [DataMember(Name = "tag_name")]
            public string Tag { get; set; }

            [DataMember(Name = "assets")]
            public AssetData[] Assets { get; set; }
        }

        [DataContract]
        private class AssetData
        {
            [DataMember(Name = "name")]
            public string Name { get; set; }

            [DataMember(Name = "browser_download_url")]
            public string Url { get; set; }

            [DataMember(Name = "digest")]
            public string Digest { get; set; }
        }
    }
}

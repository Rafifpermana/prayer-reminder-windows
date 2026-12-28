using System;
using System.IO;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;

namespace PengingatSholat
{
    public class UpdateChecker
    {
        // Halaman yang dibuka pemakai. Alamatnya tetap, tidak diambil dari balasan layanan
        public const string DownloadPage =
            "https://github.com/Rafifpermana/prayer-reminder-windows/releases/latest";

        private const string ServiceUrl =
            "https://api.github.com/repos/Rafifpermana/prayer-reminder-windows/releases/latest";
        private static readonly TimeSpan NormalInterval = TimeSpan.FromHours(24);
        private static readonly TimeSpan RetryInterval = TimeSpan.FromHours(1);
        private static readonly HttpClient Http = CreateClient();

        private readonly Func<string, Task<string>> download;
        private readonly Version current;
        private DateTimeOffset lastCheck = DateTimeOffset.MinValue;
        private TimeSpan interval = RetryInterval;
        private bool isChecking;

        public event EventHandler Found;

        public static Version CurrentVersion
        {
            get { return Normalize(typeof(UpdateChecker).Assembly.GetName().Version); }
        }

        // Versi yang lebih baru dari yang terpasang, atau null kalau tidak ada
        public Version Available { get; private set; }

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
            Version latest = null;

            try
            {
                latest = Parse(await download(ServiceUrl));
                interval = NormalInterval;
            }
            catch (Exception e)
            {
                interval = RetryInterval;
                Log.Write("Gagal mengecek versi baru: " + e.Message);
            }

            isChecking = false;

            if (latest > current && latest != Available)
            {
                Available = latest;
                Log.Write("Versi baru tersedia: " + latest);
                Found?.Invoke(this, EventArgs.Empty);
            }
        }

        // Dipanggil saat internet tersambung. Hanya berguna kalau pengecekan terakhir gagal
        public void Retry()
        {
            if (interval == RetryInterval)
            {
                lastCheck = DateTimeOffset.MinValue;
            }
        }

        public static Version Parse(string json)
        {
            string tag = Deserialize(json)?.Tag ?? "";
            Version version;

            if (!Version.TryParse(tag.TrimStart('v'), out version))
            {
                throw new FormatException("Nomor versi tidak dikenali: " + tag);
            }

            return Normalize(version);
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

        private static Release Deserialize(string json)
        {
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(Release));

            using (MemoryStream stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                try
                {
                    return (Release)serializer.ReadObject(stream);
                }
                catch (SerializationException e)
                {
                    throw new FormatException("Balasan bukan JSON", e);
                }
            }
        }

        [DataContract]
        private class Release
        {
            [DataMember(Name = "tag_name")]
            public string Tag { get; set; }
        }
    }
}

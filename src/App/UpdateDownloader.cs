using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace PengingatSholat
{
    public class UpdateDownloader
    {
        private const string FileName = "PrayerReminder-Setup.exe";
        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30),
        };

        private readonly Func<string, Task<HttpResponseMessage>> request;
        private readonly string folder;
        private readonly TimeSpan patience;

        public UpdateDownloader()
            : this(
                url => Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead),
                Path.Combine(Log.Folder, "Update"),
                TimeSpan.FromSeconds(30)
            ) { }

        public UpdateDownloader(
            Func<string, Task<HttpResponseMessage>> request,
            string folder,
            TimeSpan patience
        )
        {
            this.request = request;
            this.folder = folder;
            this.patience = patience;
        }

        // Mengembalikan alamat berkas yang sudah diperiksa. Kalau gagal, sisanya dihapus
        public async Task<string> DownloadAsync(Release release, IProgress<int> progress)
        {
            Clean();
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, FileName);

            try
            {
                await SaveAsync(release.Url, path, progress);

                if (Fingerprint(path) != release.Sha256)
                {
                    throw new InvalidDataException("Sidik jari berkas tidak cocok");
                }

                return path;
            }
            catch (Exception)
            {
                Clean();
                throw;
            }
        }

        public void Clean()
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
            catch (Exception)
            {
                // Masih dipakai pemasang. Dihapus lain kali
            }
        }

        private async Task SaveAsync(string url, string path, IProgress<int> progress)
        {
            using (HttpResponseMessage response = await request(url))
            {
                response.EnsureSuccessStatusCode();
                long? total = response.Content.Headers.ContentLength;

                using (Stream source = await response.Content.ReadAsStreamAsync())
                using (FileStream target = File.Create(path))
                {
                    await CopyAsync(source, target, total, progress);
                }
            }
        }

        private async Task CopyAsync(
            Stream source,
            Stream target,
            long? total,
            IProgress<int> progress
        )
        {
            byte[] buffer = new byte[64 * 1024];
            long done = 0;
            int lastPercent = -1;
            int count;

            while ((count = await ReadAsync(source, buffer)) > 0)
            {
                await target.WriteAsync(buffer, 0, count);
                done += count;
                int percent = total > 0 ? (int)(done * 100 / total) : lastPercent;

                if (percent != lastPercent)
                {
                    progress.Report(percent);
                    lastPercent = percent;
                }
            }
        }

        // Menyerah kalau tidak ada data sama sekali selama batas waktunya
        private async Task<int> ReadAsync(Stream source, byte[] buffer)
        {
            Task<int> read = source.ReadAsync(buffer, 0, buffer.Length);

            if (await Task.WhenAny(read, Task.Delay(patience)) != read)
            {
                throw new TimeoutException("Unduhan berhenti di tengah jalan");
            }

            return await read;
        }

        private static string Fingerprint(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream file = File.OpenRead(path))
            {
                return string.Concat(sha.ComputeHash(file).Select(x => x.ToString("x2")));
            }
        }
    }
}

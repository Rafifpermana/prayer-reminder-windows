using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace PengingatSholat.Tests
{
    public class UpdateDownloaderTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "uji-" + Guid.NewGuid());
        private readonly byte[] content = Enumerable
            .Range(0, 300000)
            .Select(x => (byte)(x * 7))
            .ToArray();
        private readonly ProgressList progress = new ProgressList();
        private readonly UpdateDownloader downloader;
        private readonly Release release;
        private HttpResponseMessage response;
        private string requestedUrl;

        public UpdateDownloaderTests()
        {
            downloader = new UpdateDownloader(Request, folder, TimeSpan.FromSeconds(10));
            response = Response(new SlowStream(content), content.Length);

            using (SHA256 sha = SHA256.Create())
            {
                release = new Release
                {
                    Version = new Version(1, 1, 0),
                    Url = "https://github.com/uji.exe",
                    Sha256 = string.Concat(sha.ComputeHash(content).Select(x => x.ToString("x2"))),
                };
            }
        }

        public void Dispose()
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task Download_SavesTheSameFile()
        {
            string path = await downloader.DownloadAsync(release, progress);

            Assert.Equal(release.Url, requestedUrl);
            Assert.Equal(Path.Combine(folder, "PrayerReminder-Setup.exe"), path);
            Assert.Equal(content, File.ReadAllBytes(path));
        }

        [Fact]
        public async Task Download_ReportsProgressUpTo100()
        {
            await downloader.DownloadAsync(release, progress);

            Assert.True(progress.Values.Count > 2);
            Assert.Equal(progress.Values.Distinct().OrderBy(x => x), progress.Values);
            Assert.Equal(100, progress.Values.Last());
        }

        [Fact]
        public async Task Download_UnknownLength_StillWorks()
        {
            response = Response(new SlowStream(content), null);

            string path = await downloader.DownloadAsync(release, progress);

            Assert.Equal(content.Length, new FileInfo(path).Length);
            Assert.Empty(progress.Values);
        }

        [Fact]
        public async Task Download_ChangedFile_IsDeleted()
        {
            content[1000]++;

            await Assert.ThrowsAsync<InvalidDataException>(() =>
                downloader.DownloadAsync(release, progress)
            );

            Assert.False(Directory.Exists(folder));
        }

        [Fact]
        public async Task Download_CutShort_IsDeleted()
        {
            response = Response(new SlowStream(content.Take(5000).ToArray()), content.Length);

            await Assert.ThrowsAsync<InvalidDataException>(() =>
                downloader.DownloadAsync(release, progress)
            );

            Assert.False(Directory.Exists(folder));
        }

        [Fact]
        public async Task Download_NoMoreData_GivesUp()
        {
            UpdateDownloader impatient = new UpdateDownloader(
                Request,
                folder,
                TimeSpan.FromMilliseconds(100)
            );
            response = Response(new SlowStream(content) { Delay = 1000 }, content.Length);

            await Assert.ThrowsAsync<TimeoutException>(() =>
                impatient.DownloadAsync(release, progress)
            );

            Assert.False(Directory.Exists(folder));
        }

        [Fact]
        public async Task Download_NotFound_IsRejected()
        {
            response = new HttpResponseMessage(HttpStatusCode.NotFound);

            await Assert.ThrowsAsync<HttpRequestException>(() =>
                downloader.DownloadAsync(release, progress)
            );
        }

        [Fact]
        public async Task Download_RemovesOldLeftovers()
        {
            string oldFile = Path.Combine(folder, "lama.dll");
            Directory.CreateDirectory(folder);
            File.WriteAllText(oldFile, "sisa");

            await downloader.DownloadAsync(release, progress);

            Assert.False(File.Exists(oldFile));
        }

        [Fact]
        public async Task Clean_FileInUse_IsLeftForLater()
        {
            string path = await downloader.DownloadAsync(release, progress);

            using (File.OpenRead(path))
            {
                downloader.Clean();
                Assert.True(File.Exists(path));
            }

            downloader.Clean();
            Assert.False(Directory.Exists(folder));
        }

        private Task<HttpResponseMessage> Request(string url)
        {
            requestedUrl = url;

            return Task.FromResult(response);
        }

        private static HttpResponseMessage Response(Stream stream, long? length)
        {
            HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(stream),
            };
            response.Content.Headers.ContentLength = length;

            return response;
        }

        // Meniru sambungan internet: panjangnya tidak diketahui, dan bisa berhenti mengirim
        private class SlowStream : MemoryStream
        {
            public int Delay { get; set; }

            public SlowStream(byte[] data)
                : base(data) { }

            public override bool CanSeek
            {
                get { return false; }
            }

            public override async Task<int> ReadAsync(
                byte[] buffer,
                int offset,
                int count,
                CancellationToken token
            )
            {
                await Task.Delay(Delay);

                return Read(buffer, offset, count);
            }
        }

        private class ProgressList : IProgress<int>
        {
            public List<int> Values { get; } = new List<int>();

            public void Report(int value)
            {
                Values.Add(value);
            }
        }
    }
}

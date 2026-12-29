using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace PengingatSholat.Tests
{
    public class UpdateCheckerTests : IDisposable
    {
        private const string FileUrl =
            "https://github.com/Rafifpermana/prayer-reminder-windows/releases/download/baru/PrayerReminder-Setup.exe";
        private static readonly string Hash = new string('a', 64);
        private static readonly DateTimeOffset Start = new DateTimeOffset(
            new DateTime(2027, 1, 25, 7, 0, 0),
            TimeSpan.FromHours(7)
        );

        private readonly string folder = Path.Combine(Path.GetTempPath(), "uji-" + Guid.NewGuid());
        private readonly UpdateChecker checker;
        private string response = Json("v1.0.2");
        private int requestCount;
        private int changeCount;

        public UpdateCheckerTests()
        {
            Log.Folder = folder;
            checker = new UpdateChecker(Download, new Version(1, 0, 2));
            checker.Changed += (s, e) => changeCount++;
        }

        public void Dispose()
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void Parse_ReadsVersionFileAndFingerprint()
        {
            Release release = UpdateChecker.Parse(Json("v1.1.0"));

            Assert.Equal(new Version(1, 1, 0), release.Version);
            Assert.Equal(FileUrl, release.Url);
            Assert.Equal(Hash, release.Sha256);
        }

        [Theory]
        [InlineData("1.1.0", "1.1.0")]
        [InlineData("v1.1", "1.1.0")]
        [InlineData("v1.10.0", "1.10.0")]
        public void Parse_ReadsTag(string tag, string expected)
        {
            Assert.Equal(Version.Parse(expected), UpdateChecker.Parse(Json(tag)).Version);
        }

        [Theory]
        [InlineData("")]
        [InlineData("<html></html>")]
        [InlineData("{\"message\":\"Not Found\"}")]
        [InlineData("{\"tag_name\":null}")]
        [InlineData("{\"tag_name\":\"v1.1.0\"}")]
        [InlineData("{\"tag_name\":\"v1.1.0\",\"assets\":[]}")]
        public void Parse_UnknownResponse_IsRejected(string json)
        {
            Assert.Throws<FormatException>(() => UpdateChecker.Parse(json));
        }

        [Theory]
        [InlineData("v1.1.0", "terbaru")]
        [InlineData("PrayerReminder-Setup.exe\"", "Lain.exe\"")]
        [InlineData("https://github.com/", "https://example.com/")]
        [InlineData("https://github.com/", "https://github.com.example.com/")]
        [InlineData("https://github.com/", "http://github.com/")]
        [InlineData("sha256:", "md5:")]
        [InlineData("sha256:aaaa", "sha256:")]
        public void Parse_UnsafeFile_IsRejected(string part, string replacement)
        {
            string json = Json("v1.1.0");
            Assert.Contains(part, json);

            Assert.Throws<FormatException>(() =>
                UpdateChecker.Parse(json.Replace(part, replacement))
            );
        }

        [Fact]
        public async Task Check_NewerVersion_IsAnnouncedOnce()
        {
            response = Json("v1.1.0");

            await checker.CheckAsync(Start);
            await checker.CheckAsync(Start.AddDays(1));

            Assert.Equal(new Version(1, 1, 0), checker.Available.Version);
            Assert.Equal(2, requestCount);
            Assert.Equal(1, changeCount);
        }

        [Theory]
        [InlineData("v1.0.2")]
        [InlineData("v1.0.1")]
        public async Task Check_SameOrOlderVersion_IsIgnored(string tag)
        {
            response = Json(tag);

            await checker.CheckAsync(Start);

            Assert.Null(checker.Available);
            Assert.Equal(0, changeCount);
        }

        [Fact]
        public async Task Check_ReleaseWithdrawn_IsForgotten()
        {
            response = Json("v1.1.0");
            await checker.CheckAsync(Start);

            response = Json("v1.0.2");
            await checker.CheckAsync(Start.AddDays(1));

            Assert.Null(checker.Available);
            Assert.Equal(2, changeCount);
        }

        [Fact]
        public async Task Check_FileReplaced_UsesNewFingerprint()
        {
            string newHash = new string('b', 64);
            response = Json("v1.1.0");
            await checker.CheckAsync(Start);

            response = response.Replace(Hash, newHash);
            await checker.CheckAsync(Start.AddDays(1));

            Assert.Equal(newHash, checker.Available.Sha256);
            Assert.Equal(1, changeCount);
        }

        [Fact]
        public async Task Check_OncePerDay()
        {
            await checker.CheckAsync(Start);
            await checker.CheckAsync(Start.AddHours(23));
            Assert.Equal(1, requestCount);

            await checker.CheckAsync(Start.AddHours(24));
            Assert.Equal(2, requestCount);
        }

        [Fact]
        public async Task Check_Failed_TriesAgainAfterOneHour()
        {
            response = null;

            await checker.CheckAsync(Start);
            await checker.CheckAsync(Start.AddMinutes(59));
            Assert.Equal(1, requestCount);
            Assert.Null(checker.Available);

            response = Json("v1.1.0");
            await checker.CheckAsync(Start.AddMinutes(60));
            Assert.Equal(new Version(1, 1, 0), checker.Available.Version);
        }

        [Fact]
        public async Task Check_FailedLater_KeepsWhatWasFound()
        {
            response = Json("v1.1.0");
            await checker.CheckAsync(Start);

            response = null;
            await checker.CheckAsync(Start.AddDays(1));

            Assert.Equal(new Version(1, 1, 0), checker.Available.Version);
            Assert.Equal(1, changeCount);
        }

        [Fact]
        public async Task Retry_OnlyMattersAfterFailure()
        {
            response = null;
            await checker.CheckAsync(Start);
            checker.Retry();
            response = Json("v1.0.2");
            await checker.CheckAsync(Start.AddMinutes(1));
            Assert.Equal(2, requestCount);

            checker.Retry();
            await checker.CheckAsync(Start.AddMinutes(2));
            Assert.Equal(2, requestCount);
        }

        [Fact]
        public async Task Check_StillWaiting_DoesNotAskTwice()
        {
            TaskCompletionSource<string> pending = new TaskCompletionSource<string>();
            int count = 0;
            UpdateChecker slow = new UpdateChecker(
                url =>
                {
                    count++;
                    return pending.Task;
                },
                new Version(1, 0, 2)
            );

            Task first = slow.CheckAsync(Start);
            await slow.CheckAsync(Start.AddDays(2));
            pending.SetResult(Json("v1.1.0"));
            await first;

            Assert.Equal(1, count);
        }

        private Task<string> Download(string url)
        {
            requestCount++;

            return response == null
                ? throw new InvalidOperationException("tidak ada internet")
                : Task.FromResult(response);
        }

        // Meniru balasan GitHub, hanya bagian yang dipakai aplikasi
        private static string Json(string tag)
        {
            return "{\"tag_name\":\""
                + tag
                + "\",\"assets\":[{\"name\":\"catatan.txt\"},"
                + "{\"name\":\"PrayerReminder-Setup.exe\",\"browser_download_url\":\""
                + FileUrl
                + "\",\"digest\":\"sha256:"
                + Hash
                + "\"}]}";
        }
    }
}

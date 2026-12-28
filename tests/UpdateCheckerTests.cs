using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace PengingatSholat.Tests
{
    public class UpdateCheckerTests : IDisposable
    {
        private static readonly DateTimeOffset Start = new DateTimeOffset(
            new DateTime(2027, 2, 1, 7, 0, 0),
            TimeSpan.FromHours(7)
        );

        private readonly string folder = Path.Combine(Path.GetTempPath(), "uji-" + Guid.NewGuid());
        private readonly UpdateChecker checker;
        private string response = Release("v1.1.0");
        private int downloadCount;
        private int foundCount;

        public UpdateCheckerTests()
        {
            Log.Folder = folder;
            checker = new UpdateChecker(Download, new Version(1, 1, 0));
            checker.Found += (s, e) => foundCount++;
        }

        public void Dispose()
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData("v1.2.0", "1.2.0")]
        [InlineData("1.2.0", "1.2.0")]
        [InlineData("v1.2", "1.2.0")]
        [InlineData("v1.10.0", "1.10.0")]
        public void Parse_ReadsTag(string tag, string expected)
        {
            Assert.Equal(Version.Parse(expected), UpdateChecker.Parse(Release(tag)));
        }

        [Theory]
        [InlineData("")]
        [InlineData("<html></html>")]
        [InlineData("{\"message\":\"Not Found\"}")]
        [InlineData("{\"tag_name\":\"terbaru\"}")]
        [InlineData("{\"tag_name\":null}")]
        public void Parse_UnknownResponse_IsRejected(string json)
        {
            Assert.Throws<FormatException>(() => UpdateChecker.Parse(json));
        }

        [Fact]
        public async Task Check_NewerVersion_IsAnnouncedOnce()
        {
            response = Release("v1.2.0");

            await checker.CheckAsync(Start);
            await checker.CheckAsync(Start.AddDays(1));

            Assert.Equal(new Version(1, 2, 0), checker.Available);
            Assert.Equal(2, downloadCount);
            Assert.Equal(1, foundCount);
        }

        [Theory]
        [InlineData("v1.1.0")]
        [InlineData("v1.0.1")]
        public async Task Check_SameOrOlderVersion_IsIgnored(string tag)
        {
            response = Release(tag);

            await checker.CheckAsync(Start);

            Assert.Null(checker.Available);
            Assert.Equal(0, foundCount);
        }

        [Fact]
        public async Task Check_OncePerDay()
        {
            await checker.CheckAsync(Start);
            await checker.CheckAsync(Start.AddHours(23));
            Assert.Equal(1, downloadCount);

            await checker.CheckAsync(Start.AddHours(24));
            Assert.Equal(2, downloadCount);
        }

        [Fact]
        public async Task Check_Failed_TriesAgainAfterOneHour()
        {
            response = null;

            await checker.CheckAsync(Start);
            await checker.CheckAsync(Start.AddMinutes(59));
            Assert.Equal(1, downloadCount);
            Assert.Null(checker.Available);

            response = Release("v1.2.0");
            await checker.CheckAsync(Start.AddMinutes(60));
            Assert.Equal(new Version(1, 2, 0), checker.Available);
        }

        [Fact]
        public async Task Retry_OnlyMattersAfterFailure()
        {
            response = null;
            await checker.CheckAsync(Start);
            checker.Retry();
            response = Release("v1.1.0");
            await checker.CheckAsync(Start.AddMinutes(1));
            Assert.Equal(2, downloadCount);

            checker.Retry();
            await checker.CheckAsync(Start.AddMinutes(2));
            Assert.Equal(2, downloadCount);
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
                new Version(1, 1, 0)
            );

            Task first = slow.CheckAsync(Start);
            await slow.CheckAsync(Start.AddDays(2));
            pending.SetResult(Release("v1.2.0"));
            await first;

            Assert.Equal(1, count);
        }

        private Task<string> Download(string url)
        {
            downloadCount++;

            return response == null
                ? throw new InvalidOperationException("tidak ada internet")
                : Task.FromResult(response);
        }

        private static string Release(string tag)
        {
            return "{\"html_url\":\"https://example.com\",\"tag_name\":\"" + tag + "\"}";
        }
    }
}

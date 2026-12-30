using System.IO.Compression;
using Microsoft.Extensions.Caching.Memory;
using NuGetMcpServer.Configuration;
using NuGetMcpServer.Services;
using NuGetMcpServer.Tests.Helpers;
using Xunit;
using static NuGetMcpServer.Extensions.ProgressNotifier;

namespace NuGetMcpServer.Tests.Services
{
    public class NuGetPackageServiceTests : TestBase
    {
        private readonly TestLogger<NuGetPackageService> _packageLogger;
        private readonly NuGetPackageService _packageService;

        public NuGetPackageServiceTests(ITestOutputHelper testOutput) : base(testOutput)
        {
            _packageLogger = new TestLogger<NuGetPackageService>(TestOutput);
            _packageService = CreateNuGetPackageService();
        }

        [Fact]
        public async Task GetLatestVersion_ReturnsValidVersion()
        {
            // Test with a known package
            var packageId = "DimonSmart.MazeGenerator";

            var version = await _packageService.GetLatestVersion(packageId);

            // Assert
            Assert.NotNull(version);
            Assert.NotEmpty(version);
            TestOutput.WriteLine($"Latest version for {packageId}: {version}");
        }

        [Fact]
        public async Task DownloadPackageAsync_ReturnsValidPackage()
        {
            // Test with a known package
            var packageId = "DimonSmart.MazeGenerator";
            var version = await _packageService.GetLatestVersion(packageId);

            // Download the package
            using var packageStream = await _packageService.DownloadPackageAsync(packageId, version, VoidProgressNotifier);

            // Assert
            Assert.NotNull(packageStream);
            Assert.True(packageStream.Length > 0);
            TestOutput.WriteLine($"Downloaded {packageId} version {version}, size: {packageStream.Length} bytes");
        }

        [Fact]
        public async Task SearchPackagesAsync_WithValidQuery_ReturnsResults()
        {
            // Search for a common package type
            var query = "json";

            var results = await _packageService.SearchPackagesAsync(query, 5, cancellationToken: TestContext.Current.CancellationToken);

            // Assert
            Assert.NotNull(results);
            Assert.NotEmpty(results);
            Assert.True(results.Count <= 5);

            foreach (var package in results)
            {
                Assert.NotEmpty(package.PackageId);
                Assert.NotEmpty(package.Version);
                Assert.True(package.DownloadCount >= 0);
            }

            TestOutput.WriteLine($"Found {results.Count} packages for query '{query}':");
            foreach (var package in results.Take(3))
            {
                TestOutput.WriteLine($"- {package.PackageId} v{package.Version} ({package.DownloadCount:N0} downloads)");
            }
        }

        [Fact]
        public async Task SearchPackagesAsync_WithEmptyQuery_ReturnsEmptyList()
        {
            var results = await _packageService.SearchPackagesAsync("", 10, cancellationToken: TestContext.Current.CancellationToken);

            Assert.NotNull(results);
            Assert.Empty(results);
        }

        [Fact]
        public async Task SearchPackagesAsync_WithObscureQuery_MayReturnEmptyResults()
        {
            // Use a very specific query that likely won't match anything
            var query = "veryrarepackagenamethatdoesnotexist12345xyz";

            var results = await _packageService.SearchPackagesAsync(query, 10, cancellationToken: TestContext.Current.CancellationToken);

            // Assert - this should return empty results
            Assert.NotNull(results);
            TestOutput.WriteLine($"Search for obscure query '{query}' returned {results.Count} results");
        }

        [Fact]
        public async Task DownloadPackageAsync_UsesCacheForSubsequentCalls()
        {
            const string packageId = "Test.Package";
            const string version = "1.0.0";

            var tempRoot = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(tempRoot);
            var packagePath = Path.Combine(tempRoot, $"{packageId}.{version}.nupkg");
            CreateTestPackage(packagePath, packageId, version, "initial");

            try
            {
                var cache = new MemoryCache(new MemoryCacheOptions());
                var meta = CreateMetaPackageDetector();
                var options = new NuGetSourceOptions
                {
                    Sources = [tempRoot]
                };
                var service = new NuGetPackageService(_packageLogger, meta, cache, options);

                using var first = await service.DownloadPackageAsync(packageId, version, VoidProgressNotifier);
                var firstBytes = first.ToArray();

                CreateTestPackage(packagePath, packageId, version, "updated");
                using var second = await service.DownloadPackageAsync(packageId, version, VoidProgressNotifier);

                Assert.Equal(firstBytes, second.ToArray());
            }
            finally
            {
                try
                {
                    Directory.Delete(tempRoot, true);
                }
                catch
                {
                    // Ignore cleanup failures on CI/locked files.
                }
            }
        }

        [Fact]
        public async Task GetPackageFileAsync_ReadsRequestedChunkAndPreservesBinaryBytes()
        {
            const string id = "Test.Bytes";
            const string version = "1.0.0";
            var folder = Directory.CreateTempSubdirectory();
            try
            {
                var path = Path.Combine(folder.FullName, $"{id}.{version}.nupkg");
                var payload = Enumerable.Range(0, 100000).Select(i => (byte)(i % 128)).ToArray();
                CreateTestPackage(path, id, version, "test", payload);
                using var cache = new MemoryCache(new MemoryCacheOptions());
                var service = new NuGetPackageService(_packageLogger, CreateMetaPackageDetector(), cache,
                    new NuGetSourceOptions { Sources = [folder.FullName] });
                var result = await service.GetPackageFileAsync(id, version, "payload.bin", 123, 90000);
                Assert.True(result.IsBinary);
                Assert.Equal(payload.AsSpan(123, 90000).ToArray(), Convert.FromBase64String(result.Content));
                var end = await service.GetPackageFileAsync(id, version, "payload.bin", 99990, 100);
                Assert.Equal(payload.AsSpan(99990).ToArray(), end.IsBinary ? Convert.FromBase64String(end.Content) : System.Text.Encoding.UTF8.GetBytes(end.Content));
            }
            finally
            {
                folder.Delete(recursive: true);
            }
        }

        private static void CreateTestPackage(string path, string packageId, string version, string description, byte[]? payload = null)
        {
            using var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                var nuspecEntry = archive.CreateEntry($"{packageId}.nuspec");
                using (var writer = new StreamWriter(nuspecEntry.Open()))
                    writer.Write($@"<?xml version=""1.0""?>
<package>
  <metadata>
    <id>{packageId}</id>
    <version>{version}</version>
    <authors>Test</authors>
    <description>{description}</description>
  </metadata>
</package>");
                if (payload != null)
                {
                    using var data = archive.CreateEntry("payload.bin").Open();
                    data.Write(payload);
                }
            }

            File.WriteAllBytes(path, stream.ToArray());
        }
    }
}

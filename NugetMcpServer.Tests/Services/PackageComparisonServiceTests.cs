using System.IO.Compression;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NuGetMcpServer.Configuration;
using NuGetMcpServer.Services;
using NuGetMcpServer.Tests.Helpers;

namespace NuGetMcpServer.Tests.Services;

public sealed class PackageComparisonServiceTests
{
    [Fact]
    public async Task CompareVersions_HandlesSameTypeNameInDifferentAssemblies()
    {
        const string id = "Fixture.Comparison";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var bytes = File.ReadAllBytes(BuildOutputPaths.FindProjectAssembly("TestLibraries/TestLibrary.V1", "TestLibrary.V1.dll"));
            foreach (var version in new[] { "1.0.0", "2.0.0" })
            {
                using var archive = ZipFile.Open(Path.Combine(folder.FullName, $"{id}.{version}.nupkg"), ZipArchiveMode.Create);
                using (var manifest = new StreamWriter(archive.CreateEntry($"{id}.nuspec").Open()))
                    manifest.Write($"<package><metadata><id>{id}</id><version>{version}</version><authors>Test</authors><description>Fixture</description></metadata></package>");
                foreach (var name in new[] { "A.dll", "B.dll" })
                {
                    using var entry = archive.CreateEntry($"lib/net10.0/{name}").Open();
                    entry.Write(bytes);
                }
            }

            using var cache = new MemoryCache(new MemoryCacheOptions());
            var packageService = new NuGetPackageService(NullLogger<NuGetPackageService>.Instance,
                new MetaPackageDetector(NullLogger<MetaPackageDetector>.Instance), cache,
                new NuGetSourceOptions { Sources = [folder.FullName] });
            var archives = new ArchiveProcessingService(NullLogger<ArchiveProcessingService>.Instance,
                packageService, new PackageMetadataReader(NullLogger<PackageMetadataReader>.Instance));
            var comparison = new PackageComparisonService(archives, NullLogger<PackageComparisonService>.Instance);

            var result = await comparison.CompareVersionsAsync(id, "1.0.0", "2.0.0", cancellationToken: TestContext.Current.CancellationToken);

            Assert.Empty(result.Changes);
            Assert.Equal(0, result.Summary.TotalChanges);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}

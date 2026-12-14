using System.Net;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Tests.Api;

/// <summary>Zbudowany frontend w wwwroot (obraz Dockera): pliki statyczne zamiast index.html, reszta ścieżek → index.html.</summary>
[Collection("api")]
public class StaticFilesApiTests(ApiFactory api)
{
    [Fact]
    public async Task Assets_are_served_as_files_and_other_paths_fall_back_to_index()
    {
        var root = Directory.CreateTempSubdirectory("wyjazdy-wwwroot").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "assets"));
            await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<!doctype html><title>Wyjazdy</title>");
            await File.WriteAllTextAsync(Path.Combine(root, "assets", "index-abc.js"), "console.log('ok')");
            await File.WriteAllTextAsync(Path.Combine(root, "manifest.webmanifest"), "{}");

            var client = api.WithWebHostBuilder(b => b.UseSetting(WebHostDefaults.WebRootKey, root)).Server.CreateClient();

            var js = await client.GetAsync("/assets/index-abc.js");
            Assert.Equal(HttpStatusCode.OK, js.StatusCode);
            Assert.Equal("text/javascript", js.Content.Headers.ContentType?.MediaType);
            Assert.Equal("console.log('ok')", await js.Content.ReadAsStringAsync());
            Assert.Contains("immutable", js.Headers.CacheControl?.ToString());

            var manifest = await client.GetAsync("/manifest.webmanifest");
            Assert.Equal("{}", await manifest.Content.ReadAsStringAsync());

            foreach (var path in new[] { "/", "/jakas/sciezka" })
            {
                var page = await client.GetAsync(path);
                Assert.Equal(HttpStatusCode.OK, page.StatusCode);
                Assert.Contains("<title>Wyjazdy</title>", await page.Content.ReadAsStringAsync());
            }
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/trips")).StatusCode);
        }
        finally { Directory.Delete(root, true); }
    }
}

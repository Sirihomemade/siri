using Microsoft.Extensions.Configuration;
using Xunit;

namespace ShmApi.Tests;

public sealed class JsonStorageServiceTests
{
    [Fact]
    public async Task InitializeDoesNotRewriteValidExistingStorage()
    {
        var path = CreateTemporaryPath();
        const string json = "{\"products\":[{\"id\":\"p1\",\"name\":\"Test\"}]}";
        await File.WriteAllTextAsync(path, json);
        try
        {
            var service = CreateService(path);

            await service.InitializeAsync();

            Assert.Equal(json, await File.ReadAllTextAsync(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task InitializeRejectsCorruptStorageWithoutOverwritingIt()
    {
        var path = CreateTemporaryPath();
        const string invalidJson = "{ invalid";
        await File.WriteAllTextAsync(path, invalidJson);
        try
        {
            var service = CreateService(path);

            await Assert.ThrowsAsync<InvalidDataException>(() => service.InitializeAsync());

            Assert.Equal(invalidJson, await File.ReadAllTextAsync(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task StorefrontFooterSettingsPersistAcrossStorageReloads()
    {
        var path = CreateTemporaryPath();
        try
        {
            var service = CreateService(path);
            await service.InitializeAsync();
            await service.SaveStorefrontFooterSettingsAsync(new ShmApi.Models.StorefrontFooterSettings
            {
                NewsletterEmail = "news@example.com",
                SocialLinks =
                [
                    new() { Id = "instagram-1", Platform = "Instagram", Url = "https://instagram.com/example" }
                ]
            });

            var reloaded = CreateService(path);
            await reloaded.InitializeAsync();
            var settings = await reloaded.GetStorefrontFooterSettingsAsync();

            Assert.Equal("news@example.com", settings.NewsletterEmail);
            Assert.Collection(
                settings.SocialLinks,
                link =>
                {
                    Assert.Equal("instagram-1", link.Id);
                    Assert.Equal("Instagram", link.Platform);
                    Assert.Equal("https://instagram.com/example", link.Url);
                });
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static ShmApi.Services.JsonStorageService CreateService(string path)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DATA_FILE"] = path })
            .Build();
        return new ShmApi.Services.JsonStorageService(configuration);
    }

    private static string CreateTemporaryPath() =>
        Path.Combine(Path.GetTempPath(), $"shmapi-storage-{Guid.NewGuid():N}.json");
}

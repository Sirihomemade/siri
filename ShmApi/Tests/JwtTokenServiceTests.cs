using Microsoft.Extensions.Configuration;
using ShmApi.Utilities;
using Xunit;

namespace ShmApi.Tests;

public sealed class JwtTokenServiceTests
{
    [Fact]
    public void CreateToken_RequiresConfiguredStrongSigningKey()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();
        var tokenService = new JwtTokenService(configuration);

        var exception = Assert.Throws<InvalidOperationException>(
            () => tokenService.CreateToken("user-id", "user@example.com"));

        Assert.Contains("at least 32 bytes", exception.Message);
    }
}

using ShmApi.Models;

namespace ShmApi.Services;

public interface ITokenService
{
    AuthTokenResponse CreateToken(string subject, string email);
}

using Microsoft.AspNetCore.Identity;
using System.Security.Cryptography;

namespace JobPilot.Infrastructure.Identity;

public sealed class DummyPasswordVerifier
{
    private readonly PasswordHasher<ApplicationUser> _hasher = new();
    private readonly ApplicationUser _dummyUser = new();
    private readonly string _dummyHash;

    public DummyPasswordVerifier()
    {
        var randomValue = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        _dummyHash = _hasher.HashPassword(_dummyUser, randomValue);
    }

    public void Verify(string suppliedPassword) =>
        _ = _hasher.VerifyHashedPassword(_dummyUser, _dummyHash, suppliedPassword);
}

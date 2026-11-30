using Microsoft.EntityFrameworkCore;
using TmgWaManager.Api.Data;
using TmgWaManager.Api.DTOs;
using TmgWaManager.Api.Entities;
using TmgWaManager.Api.Interfaces;
using TmgWaManager.Api.Repositories;

namespace TmgWaManager.Api.Services;

public class AuthService : IAuthService
{
    private readonly IRepository<User> _users;
    private readonly TmgWaManagerDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly IJwtTokenGenerator _tokens;
    private readonly IAuditService _audit;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IRepository<User> users,
        TmgWaManagerDbContext db,
        IPasswordHasher hasher,
        IJwtTokenGenerator tokens,
        IAuditService audit,
        ICurrentUserService currentUser,
        ILogger<AuthService> logger)
    {
        _users = users;
        _db = db;
        _hasher = hasher;
        _tokens = tokens;
        _audit = audit;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<AuthResponseDto> LoginAsync(LoginRequestDto request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email);

        if (user is null || !user.IsActive || !_hasher.Verify(request.Password, user.PasswordHash))
        {
            // Pesan sengaja samar: jangan beri tahu apakah email-nya terdaftar.
            _logger.LogWarning("Percobaan login gagal untuk {Email}", email);
            await _audit.LogAsync(AuditAction.LoginFailed, "User", null, $"Login gagal untuk {email}");
            throw new UnauthorizedAccessException("Email atau password salah.");
        }

        user.LastLoginAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.Login, "User", user.Id, $"{user.Email} login");

        var (token, expiresAt) = _tokens.Generate(user);

        return new AuthResponseDto
        {
            Token = token,
            ExpiresAtUtc = expiresAt,
            User = ToProfile(user)
        };
    }

    public async Task<UserProfileDto?> GetCurrentProfileAsync()
    {
        if (_currentUser.UserId is not { } id)
        {
            return null;
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        return user is null ? null : ToProfile(user);
    }

    private static UserProfileDto ToProfile(User user) => new()
    {
        Id = user.Id,
        Email = user.Email,
        DisplayName = user.DisplayName,
        Role = user.Role.ToString(),
        LastLoginAt = user.LastLoginAt
    };
}

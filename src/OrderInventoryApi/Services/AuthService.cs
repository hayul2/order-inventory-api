using Microsoft.EntityFrameworkCore;
using OrderInventoryApi.Common.Exceptions;
using OrderInventoryApi.Data;
using OrderInventoryApi.Domain.Entities;
using OrderInventoryApi.Domain.Enums;
using OrderInventoryApi.Dtos.Auth;
using OrderInventoryApi.Security;

namespace OrderInventoryApi.Services;

public class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly TimeProvider _timeProvider;

    public AuthService(
        AppDbContext db,
        IPasswordHasher passwordHasher,
        IJwtTokenService jwtTokenService,
        TimeProvider timeProvider)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _jwtTokenService = jwtTokenService;
        _timeProvider = timeProvider;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var email = NormalizeEmail(request.Email);
        var name = request.Name.Trim();

        if (!IsStrongEnoughPassword(request.Password))
        {
            throw new BadRequestException("WEAK_PASSWORD", "비밀번호는 8자 이상이며 영문과 숫자를 모두 포함해야 합니다.");
        }

        if (await _db.Users.AnyAsync(u => u.Email == email, cancellationToken))
        {
            throw new ConflictException("EMAIL_ALREADY_EXISTS", "이미 가입된 이메일입니다.");
        }

        var user = new User
        {
            Email = email,
            Name = name,
            PasswordHash = _passwordHasher.Hash(request.Password),
            Role = UserRole.Customer,
            CreatedAt = _timeProvider.GetUtcNow()
        };

        _db.Users.Add(user);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (Common.ConcurrencyRetry.IsUniqueConstraintViolation(ex))
        {
            throw new ConflictException("EMAIL_ALREADY_EXISTS", "이미 가입된 이메일입니다.");
        }

        return BuildAuthResponse(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var email = NormalizeEmail(request.Email);
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

        // 이메일 존재 여부를 노출하지 않도록 동일한 메시지로 실패 처리한다.
        if (user is null || !_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            throw new UnauthorizedException("INVALID_CREDENTIALS", "이메일 또는 비밀번호가 올바르지 않습니다.");
        }

        return BuildAuthResponse(user);
    }

    public async Task<UserResponse> GetMeAsync(int userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new NotFoundException("USER_NOT_FOUND", "사용자를 찾을 수 없습니다.");

        return UserResponse.From(user);
    }

    private AuthResponse BuildAuthResponse(User user)
    {
        var (token, expiresAt) = _jwtTokenService.CreateToken(user);
        return new AuthResponse
        {
            AccessToken = token,
            TokenType = "Bearer",
            ExpiresAt = expiresAt,
            User = UserResponse.From(user)
        };
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static bool IsStrongEnoughPassword(string password)
        => !string.IsNullOrWhiteSpace(password)
           && password.Length >= 8
           && password.Any(char.IsLetter)
           && password.Any(char.IsDigit);
}

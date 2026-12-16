using OrderInventoryApi.Dtos.Auth;

namespace OrderInventoryApi.Services;

public interface IAuthService
{
    /// <summary>회원가입 후 JWT를 발급한다(기본 역할: Customer).</summary>
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    /// <summary>이메일/비밀번호를 검증하고 JWT를 발급한다.</summary>
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>사용자 ID로 회원 정보를 조회한다.</summary>
    Task<UserResponse> GetMeAsync(int userId, CancellationToken cancellationToken = default);
}

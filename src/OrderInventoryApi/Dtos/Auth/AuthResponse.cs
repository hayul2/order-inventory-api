namespace OrderInventoryApi.Dtos.Auth;

/// <summary>회원가입/로그인 성공 응답(JWT 포함)</summary>
public class AuthResponse
{
    /// <summary>JWT 액세스 토큰. Authorization: Bearer {token} 헤더로 전달한다.</summary>
    public string AccessToken { get; set; } = string.Empty;

    public string TokenType { get; set; } = "Bearer";

    /// <summary>토큰 만료 시각(UTC)</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    public UserResponse User { get; set; } = new();
}

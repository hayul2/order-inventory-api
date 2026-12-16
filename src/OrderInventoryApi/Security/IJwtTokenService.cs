using OrderInventoryApi.Domain.Entities;

namespace OrderInventoryApi.Security;

/// <summary>JWT 액세스 토큰 발급기</summary>
public interface IJwtTokenService
{
    /// <summary>사용자 정보와 권한(Role) 클레임을 담은 JWT와 만료 시각을 발급한다.</summary>
    (string Token, DateTimeOffset ExpiresAt) CreateToken(User user);
}

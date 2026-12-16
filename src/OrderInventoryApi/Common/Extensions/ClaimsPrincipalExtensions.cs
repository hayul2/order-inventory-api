using System.Security.Claims;
using OrderInventoryApi.Common.Exceptions;

namespace OrderInventoryApi.Common.Extensions;

public static class ClaimsPrincipalExtensions
{
    /// <summary>JWT의 NameIdentifier 클레임에서 사용자 ID를 추출한다.</summary>
    public static int GetUserId(this ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(raw, out var userId))
        {
            throw new UnauthorizedException("INVALID_TOKEN", "인증 토큰이 유효하지 않습니다.");
        }

        return userId;
    }
}

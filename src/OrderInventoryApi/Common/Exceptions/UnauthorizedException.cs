namespace OrderInventoryApi.Common.Exceptions;

/// <summary>인증 실패(HTTP 401). 로그인 자격 증명 불일치 등</summary>
public sealed class UnauthorizedException : AppException
{
    public UnauthorizedException(string errorCode, string message)
        : base(StatusCodes.Status401Unauthorized, errorCode, "인증에 실패했습니다.", message)
    {
    }
}

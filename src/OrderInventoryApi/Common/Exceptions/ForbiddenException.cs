namespace OrderInventoryApi.Common.Exceptions;

/// <summary>인증은 되었지만 해당 리소스에 접근할 권한이 없을 때(HTTP 403)</summary>
public sealed class ForbiddenException : AppException
{
    public ForbiddenException(string errorCode, string message)
        : base(StatusCodes.Status403Forbidden, errorCode, "접근 권한이 없습니다.", message)
    {
    }
}

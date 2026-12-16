namespace OrderInventoryApi.Common.Exceptions;

/// <summary>요청 값이 도메인 규칙에 맞지 않을 때(HTTP 400)</summary>
public sealed class BadRequestException : AppException
{
    public BadRequestException(string errorCode, string message)
        : base(StatusCodes.Status400BadRequest, errorCode, "잘못된 요청입니다.", message)
    {
    }
}

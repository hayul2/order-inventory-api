namespace OrderInventoryApi.Common.Exceptions;

/// <summary>
/// 비즈니스/도메인 예외의 기반 타입.
/// <see cref="ErrorCode"/>는 클라이언트가 분기 처리할 수 있는 문자열 코드이고,
/// <see cref="StatusCode"/>는 전역 예외 처리기가 ProblemDetails의 HTTP 상태 코드로 사용한다.
/// </summary>
public abstract class AppException : Exception
{
    public int StatusCode { get; }

    public string ErrorCode { get; }

    public string Title { get; }

    protected AppException(int statusCode, string errorCode, string title, string message)
        : base(message)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        Title = title;
    }
}

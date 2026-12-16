namespace OrderInventoryApi.Common.Exceptions;

/// <summary>
/// 현재 리소스 상태나 동시성 충돌로 요청을 처리할 수 없을 때(HTTP 409).
/// 재고 부족, 중복 SKU/이메일, 허용되지 않는 주문 상태 전이, 동시성 충돌 등에 사용한다.
/// </summary>
public sealed class ConflictException : AppException
{
    public ConflictException(string errorCode, string message)
        : base(StatusCodes.Status409Conflict, errorCode, "요청을 처리할 수 없는 상태입니다.", message)
    {
    }
}

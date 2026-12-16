namespace OrderInventoryApi.Common.Exceptions;

/// <summary>요청한 리소스가 없을 때(HTTP 404)</summary>
public sealed class NotFoundException : AppException
{
    public NotFoundException(string errorCode, string message)
        : base(StatusCodes.Status404NotFound, errorCode, "리소스를 찾을 수 없습니다.", message)
    {
    }
}

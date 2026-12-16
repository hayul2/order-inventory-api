using OrderInventoryApi.Domain.Enums;

namespace OrderInventoryApi.Dtos.Orders;

/// <summary>주문 목록 조회 파라미터</summary>
public class OrderQueryParameters
{
    /// <summary>주문 상태 필터(관리자 전체 조회)</summary>
    public OrderStatus? Status { get; set; }

    /// <summary>페이지 번호(1부터 시작)</summary>
    public int Page { get; set; } = 1;

    /// <summary>페이지 크기(1~100, 기본 10)</summary>
    public int PageSize { get; set; } = 10;
}

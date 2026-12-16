namespace OrderInventoryApi.Domain.Enums;

/// <summary>주문 상태</summary>
public enum OrderStatus
{
    /// <summary>주문 생성 직후 결제 대기</summary>
    Pending = 0,

    /// <summary>결제 완료</summary>
    Paid = 1,

    /// <summary>배송 시작</summary>
    Shipped = 2,

    /// <summary>배송 완료(거래 종료)</summary>
    Completed = 3,

    /// <summary>주문 취소(재고 복구)</summary>
    Cancelled = 4
}

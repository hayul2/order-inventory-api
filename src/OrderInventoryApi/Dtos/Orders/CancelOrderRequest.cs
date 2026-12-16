using System.ComponentModel.DataAnnotations;

namespace OrderInventoryApi.Dtos.Orders;

/// <summary>주문 취소 요청(본문 생략 가능)</summary>
public class CancelOrderRequest
{
    /// <summary>취소 사유(선택)</summary>
    [StringLength(500)]
    public string? Reason { get; set; }
}

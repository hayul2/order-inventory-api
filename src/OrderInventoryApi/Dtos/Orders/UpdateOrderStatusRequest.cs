using System.ComponentModel.DataAnnotations;
using OrderInventoryApi.Domain.Enums;

namespace OrderInventoryApi.Dtos.Orders;

/// <summary>주문 상태 변경 요청(관리자). 허용: Paid, Shipped, Completed, Cancelled</summary>
public class UpdateOrderStatusRequest
{
    /// <summary>변경할 대상 상태</summary>
    [Required(ErrorMessage = "변경할 상태는 필수입니다.")]
    [EnumDataType(typeof(OrderStatus), ErrorMessage = "유효하지 않은 주문 상태입니다. (Pending, Paid, Shipped, Completed, Cancelled)")]
    public OrderStatus? Status { get; set; }

    /// <summary>취소 사유(Cancelled로 변경할 때 선택 입력)</summary>
    [StringLength(500)]
    public string? CancelReason { get; set; }
}

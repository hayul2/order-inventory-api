using System.ComponentModel.DataAnnotations;

namespace OrderInventoryApi.Dtos.Orders;

/// <summary>주문 항목 요청</summary>
public class OrderItemRequest
{
    /// <summary>상품 ID</summary>
    [Range(1, int.MaxValue, ErrorMessage = "상품 ID는 1 이상이어야 합니다.")]
    public int ProductId { get; set; }

    /// <summary>주문 수량</summary>
    [Range(1, 1000, ErrorMessage = "주문 수량은 1개 이상 1,000개 이하여야 합니다.")]
    public int Quantity { get; set; }
}

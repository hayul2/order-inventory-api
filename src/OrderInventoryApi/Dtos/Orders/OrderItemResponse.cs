namespace OrderInventoryApi.Dtos.Orders;

/// <summary>주문 항목 응답(주문 시점의 상품명/단가 스냅샷)</summary>
public class OrderItemResponse
{
    public int ProductId { get; set; }

    public string ProductSku { get; set; } = string.Empty;

    public string ProductName { get; set; } = string.Empty;

    public long UnitPrice { get; set; }

    public int Quantity { get; set; }

    public long LineTotal { get; set; }
}

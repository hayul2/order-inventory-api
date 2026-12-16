namespace OrderInventoryApi.Domain.Entities;

/// <summary>주문 상세 항목. 주문 시점의 상품명/단가를 스냅샷으로 보관한다.</summary>
public class OrderItem
{
    public int Id { get; set; }

    public int OrderId { get; set; }

    public Order Order { get; set; } = null!;

    public int ProductId { get; set; }

    public Product Product { get; set; } = null!;

    /// <summary>주문 시점의 상품명 스냅샷(이후 상품명이 바뀌어도 주문 내역은 유지)</summary>
    public string ProductName { get; set; } = string.Empty;

    public string ProductSku { get; set; } = string.Empty;

    /// <summary>주문 시점의 단가 스냅샷(원 단위 정수)</summary>
    public long UnitPrice { get; set; }

    public int Quantity { get; set; }

    /// <summary>항목 합계 = 단가 × 수량</summary>
    public long LineTotal => UnitPrice * Quantity;
}

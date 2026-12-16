using System.ComponentModel.DataAnnotations;

namespace OrderInventoryApi.Dtos.Products;

/// <summary>재고 입고 요청(관리자). 현재 재고에 quantity만큼 더한다.</summary>
public class RestockRequest
{
    /// <summary>입고 수량(1 이상)</summary>
    [Range(1, 1_000_000, ErrorMessage = "입고 수량은 1 이상 1,000,000 이하여야 합니다.")]
    public int Quantity { get; set; }
}

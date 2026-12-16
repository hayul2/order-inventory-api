using System.ComponentModel.DataAnnotations;

namespace OrderInventoryApi.Dtos.Orders;

/// <summary>주문 생성 요청. 같은 상품이 여러 줄로 들어오면 합산하여 처리한다.</summary>
public class CreateOrderRequest
{
    /// <summary>주문 항목 목록(1개 이상)</summary>
    [Required(ErrorMessage = "주문 항목은 필수입니다.")]
    [MinLength(1, ErrorMessage = "주문 항목은 1개 이상이어야 합니다.")]
    [MaxLength(50, ErrorMessage = "한 번에 주문할 수 있는 상품 종류는 최대 50개입니다.")]
    public List<OrderItemRequest> Items { get; set; } = new();
}

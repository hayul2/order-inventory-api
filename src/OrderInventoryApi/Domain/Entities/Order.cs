using System.ComponentModel.DataAnnotations;
using OrderInventoryApi.Domain.Enums;

namespace OrderInventoryApi.Domain.Entities;

/// <summary>고객 주문</summary>
public class Order
{
    public int Id { get; set; }

    /// <summary>외부 노출용 주문 번호(예: ORD-20261216-A1B2C3D4)</summary>
    public string OrderNumber { get; set; } = string.Empty;

    public int UserId { get; set; }

    public User User { get; set; } = null!;

    public OrderStatus Status { get; set; } = OrderStatus.Pending;

    /// <summary>주문 총액(원 단위 정수). 주문 시점의 단가 스냅샷으로 계산한다.</summary>
    public long TotalAmount { get; set; }

    public string? CancelReason { get; set; }

    /// <summary>
    /// 주문의 낙관적 동시성 토큰. 상태 변경/취소가 동시에 들어올 때
    /// 먼저 커밋한 요청만 성공하고 나머지는 충돌(409 또는 재시도)로 처리된다.
    /// </summary>
    [ConcurrencyCheck]
    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? PaidAt { get; set; }

    public DateTimeOffset? ShippedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }

    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
}

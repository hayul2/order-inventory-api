namespace OrderInventoryApi.Domain.Enums;

/// <summary>
/// 주문 상태 전이 규칙(상태 머신).
/// Pending → Paid → Shipped → Completed
/// Pending / Paid → Cancelled (Shipped 이후에는 취소 불가)
/// </summary>
public static class OrderStatusTransitions
{
    private static readonly Dictionary<OrderStatus, OrderStatus[]> Allowed = new()
    {
        [OrderStatus.Pending] = new[] { OrderStatus.Paid, OrderStatus.Cancelled },
        [OrderStatus.Paid] = new[] { OrderStatus.Shipped, OrderStatus.Cancelled },
        [OrderStatus.Shipped] = new[] { OrderStatus.Completed },
        [OrderStatus.Completed] = Array.Empty<OrderStatus>(),
        [OrderStatus.Cancelled] = Array.Empty<OrderStatus>()
    };

    /// <summary>해당 상태에서 취소가 가능한지(재고 복구 대상인지) 여부</summary>
    public static bool CanTransition(OrderStatus from, OrderStatus to)
        => Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    /// <summary>현재 상태에서 전이 가능한 다음 상태 목록</summary>
    public static IReadOnlyList<OrderStatus> GetNextStates(OrderStatus from)
        => Allowed.TryGetValue(from, out var targets) ? targets : Array.Empty<OrderStatus>();
}

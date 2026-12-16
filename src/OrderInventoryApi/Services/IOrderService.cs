using OrderInventoryApi.Common;
using OrderInventoryApi.Domain.Enums;
using OrderInventoryApi.Dtos.Orders;

namespace OrderInventoryApi.Services;

public interface IOrderService
{
    /// <summary>
    /// 주문을 생성한다. 상품 재고를 차감하며, 동시 주문 시 낙관적 동시성 제어로 초과 판매를 막는다.
    /// 재고 부족·동시성 충돌 시 <see cref="Common.Exceptions.ConflictException"/>(409)을 던진다.
    /// </summary>
    Task<OrderResponse> CreateOrderAsync(int userId, CreateOrderRequest request, CancellationToken cancellationToken = default);

    /// <summary>내 주문 목록을 최신순으로 조회한다.</summary>
    Task<PagedResult<OrderResponse>> GetMyOrdersAsync(int userId, OrderQueryParameters parameters, CancellationToken cancellationToken = default);

    /// <summary>전체 주문 목록을 조회한다(관리자). 상태 필터를 지원한다.</summary>
    Task<PagedResult<OrderResponse>> GetAllOrdersAsync(OrderQueryParameters parameters, CancellationToken cancellationToken = default);

    /// <summary>주문 단건을 조회한다. 고객은 본인 주문만, 관리자는 전체 주문을 조회할 수 있다.</summary>
    Task<OrderResponse> GetOrderByIdAsync(int orderId, int requesterUserId, bool isAdmin, CancellationToken cancellationToken = default);

    /// <summary>주문을 취소하고 차감했던 재고를 복구한다. 배송 시작(Shipped) 이후에는 취소할 수 없다.</summary>
    Task<OrderResponse> CancelOrderAsync(int orderId, int requesterUserId, bool isAdmin, string? reason, CancellationToken cancellationToken = default);

    /// <summary>주문 상태를 변경한다(관리자). Cancelled로 변경 시 재고를 복구한다.</summary>
    Task<OrderResponse> UpdateStatusAsync(int orderId, OrderStatus targetStatus, string? cancelReason, CancellationToken cancellationToken = default);
}

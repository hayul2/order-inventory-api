using Microsoft.EntityFrameworkCore;
using OrderInventoryApi.Common;
using OrderInventoryApi.Common.Exceptions;
using OrderInventoryApi.Data;
using OrderInventoryApi.Domain.Entities;
using OrderInventoryApi.Domain.Enums;
using OrderInventoryApi.Dtos.Orders;

namespace OrderInventoryApi.Services;

/// <summary>
/// 주문 도메인 서비스.
///
/// [동시성 제어 설계]
/// 1. 재고 차감은 Product.Version(낙관적 동시성 토큰)을 이용한다. EF Core가 생성하는 UPDATE 문은
///    "WHERE Id = @id AND Version = @originalVersion" 조건을 포함하므로, 같은 재고를 동시에 차감하려는
///    두 요청 중 먼저 커밋한 하나만 성공하고 나머지는 DbUpdateConcurrencyException을 받는다.
/// 2. 충돌한 요청은 ChangeTracker를 비우고 최신 재고를 다시 읽어 재시도한다. 이때 재고가 부족하면
///    즉시 409 INSUFFICIENT_STOCK을 반환하므로 초과 판매(재고 음수)가 발생하지 않는다.
/// 3. 주문(Orders) + 주문 항목(OrderItems) + 상품 재고 변경은 한 번의 SaveChangesAsync로 저장되어
///    EF Core가 자동으로 하나의 트랜잭션으로 묶는다(모두 성공 또는 모두 롤백).
/// </summary>
public class OrderService : IOrderService
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _timeProvider;

    public OrderService(AppDbContext db, TimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public async Task<OrderResponse> CreateOrderAsync(int userId, CreateOrderRequest request, CancellationToken cancellationToken = default)
    {
        // 같은 상품이 여러 줄로 들어오면 합산하고, 상품 ID 순으로 정렬해 항상 같은 순서로 잠금/검증한다(교착 방지).
        var orderLines = request.Items
            .GroupBy(i => i.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(x => x.Quantity) })
            .OrderBy(x => x.ProductId)
            .ToList();

        if (orderLines.Count == 0)
        {
            throw new BadRequestException("EMPTY_ORDER", "주문 항목이 비어 있습니다.");
        }

        if (orderLines.Any(l => l.Quantity is < 1 or > 1000))
        {
            throw new BadRequestException("INVALID_QUANTITY", "주문 수량은 상품당 1개 이상 1,000개 이하여야 합니다.");
        }

        var productIds = orderLines.Select(l => l.ProductId).ToList();

        for (var attempt = 0; attempt <= ConcurrencyRetry.MaxRetries; attempt++)
        {
            try
            {
                var now = _timeProvider.GetUtcNow();
                var products = await _db.Products
                    .Where(p => productIds.Contains(p.Id))
                    .ToListAsync(cancellationToken);

                if (products.Count != productIds.Count)
                {
                    var missingIds = productIds.Except(products.Select(p => p.Id));
                    throw new NotFoundException("PRODUCT_NOT_FOUND", $"존재하지 않는 상품이 포함되어 있습니다: {string.Join(", ", missingIds)}");
                }

                var order = new Order
                {
                    OrderNumber = GenerateOrderNumber(now),
                    UserId = userId,
                    Status = OrderStatus.Pending,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                foreach (var line in orderLines)
                {
                    var product = products.Single(p => p.Id == line.ProductId);

                    if (!product.IsActive)
                    {
                        throw new ConflictException("PRODUCT_INACTIVE", $"'{product.Name}' 상품은 현재 판매하지 않습니다.");
                    }

                    if (product.Stock < line.Quantity)
                    {
                        throw new ConflictException(
                            "INSUFFICIENT_STOCK",
                            $"'{product.Name}' 상품의 재고가 부족합니다. (요청 {line.Quantity}개, 남은 재고 {product.Stock}개)");
                    }

                    product.Stock -= line.Quantity;
                    product.UpdatedAt = now;

                    order.Items.Add(new OrderItem
                    {
                        ProductId = product.Id,
                        ProductSku = product.Sku,
                        ProductName = product.Name,
                        UnitPrice = product.Price,
                        Quantity = line.Quantity
                    });
                }

                order.TotalAmount = order.Items.Sum(i => i.UnitPrice * i.Quantity);

                _db.Orders.Add(order);

                // 주문 + 주문 항목 + 상품 재고(Version 조건부 UPDATE)가 하나의 트랜잭션으로 커밋된다.
                await _db.SaveChangesAsync(cancellationToken);

                return OrderResponse.From(order);
            }
            catch (DbUpdateConcurrencyException) when (attempt < ConcurrencyRetry.MaxRetries)
            {
                // 다른 요청이 먼저 재고를 차감했다. 최신 재고를 다시 읽어 재시도(부족하면 아래에서 409).
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex) && attempt < ConcurrencyRetry.MaxRetries)
            {
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                _db.ChangeTracker.Clear();
                throw new ConflictException("CONCURRENCY_CONFLICT", "동시에 주문이 몰려 처리하지 못했습니다. 잠시 후 다시 시도해 주세요.");
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex))
            {
                _db.ChangeTracker.Clear();
                throw new ConflictException("CONCURRENCY_CONFLICT", "동시에 주문이 몰려 처리하지 못했습니다. 잠시 후 다시 시도해 주세요.");
            }
        }

        throw new ConflictException("CONCURRENCY_CONFLICT", "동시에 주문이 몰려 처리하지 못했습니다. 잠시 후 다시 시도해 주세요.");
    }

    public Task<PagedResult<OrderResponse>> GetMyOrdersAsync(int userId, OrderQueryParameters parameters, CancellationToken cancellationToken = default)
        => QueryOrdersAsync(userId, parameters, cancellationToken);

    public Task<PagedResult<OrderResponse>> GetAllOrdersAsync(OrderQueryParameters parameters, CancellationToken cancellationToken = default)
        => QueryOrdersAsync(null, parameters, cancellationToken);

    public async Task<OrderResponse> GetOrderByIdAsync(int orderId, int requesterUserId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Where(o => o.Id == orderId)
            .Select(OrderProjection)
            .FirstOrDefaultAsync(cancellationToken);

        if (order is null)
        {
            throw new NotFoundException("ORDER_NOT_FOUND", $"주문(ID={orderId})을 찾을 수 없습니다.");
        }

        if (!isAdmin && order.UserId != requesterUserId)
        {
            throw new ForbiddenException("ORDER_ACCESS_DENIED", "본인의 주문만 조회할 수 있습니다.");
        }

        return order;
    }

    public async Task<OrderResponse> CancelOrderAsync(int orderId, int requesterUserId, bool isAdmin, string? reason, CancellationToken cancellationToken = default)
    {
        for (var attempt = 0; attempt <= ConcurrencyRetry.MaxRetries; attempt++)
        {
            try
            {
                var order = await _db.Orders
                    .Include(o => o.Items)
                    .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken)
                    ?? throw new NotFoundException("ORDER_NOT_FOUND", $"주문(ID={orderId})을 찾을 수 없습니다.");

                if (!isAdmin && order.UserId != requesterUserId)
                {
                    throw new ForbiddenException("ORDER_ACCESS_DENIED", "본인의 주문만 취소할 수 있습니다.");
                }

                if (order.Status == OrderStatus.Cancelled)
                {
                    throw new ConflictException("ORDER_ALREADY_CANCELLED", "이미 취소된 주문입니다.");
                }

                if (!OrderStatusTransitions.CanTransition(order.Status, OrderStatus.Cancelled))
                {
                    throw new ConflictException(
                        "INVALID_ORDER_STATE",
                        $"'{order.Status}' 상태의 주문은 취소할 수 없습니다. (배송 시작 이후에는 취소할 수 없습니다)");
                }

                var now = _timeProvider.GetUtcNow();
                await RestoreStockAsync(order, now, cancellationToken);

                order.Status = OrderStatus.Cancelled;
                order.CancelledAt = now;
                order.UpdatedAt = now;
                order.CancelReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

                await _db.SaveChangesAsync(cancellationToken);
                return OrderResponse.From(order);
            }
            catch (DbUpdateConcurrencyException) when (attempt < ConcurrencyRetry.MaxRetries)
            {
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex) && attempt < ConcurrencyRetry.MaxRetries)
            {
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                _db.ChangeTracker.Clear();
                throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 주문 또는 재고를 먼저 변경했습니다. 다시 시도해 주세요.");
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex))
            {
                _db.ChangeTracker.Clear();
                throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 주문 또는 재고를 먼저 변경했습니다. 다시 시도해 주세요.");
            }
        }

        throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 주문 또는 재고를 먼저 변경했습니다. 다시 시도해 주세요.");
    }

    public async Task<OrderResponse> UpdateStatusAsync(int orderId, OrderStatus targetStatus, string? cancelReason, CancellationToken cancellationToken = default)
    {
        if (targetStatus == OrderStatus.Pending)
        {
            throw new BadRequestException("INVALID_TARGET_STATUS", "Pending 상태로는 변경할 수 없습니다.");
        }

        // 취소는 재고 복구가 필요하므로 고객 취소와 동일한 로직(관리자 권한)을 재사용한다.
        if (targetStatus == OrderStatus.Cancelled)
        {
            return await CancelOrderAsync(orderId, requesterUserId: 0, isAdmin: true, cancelReason, cancellationToken);
        }

        for (var attempt = 0; attempt <= ConcurrencyRetry.MaxRetries; attempt++)
        {
            try
            {
                var order = await _db.Orders
                    .Include(o => o.Items)
                    .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken)
                    ?? throw new NotFoundException("ORDER_NOT_FOUND", $"주문(ID={orderId})을 찾을 수 없습니다.");

                // 멱등 처리: 이미 같은 상태라면 변경 없이 현재 주문을 반환한다.
                if (order.Status == targetStatus)
                {
                    return OrderResponse.From(order);
                }

                if (!OrderStatusTransitions.CanTransition(order.Status, targetStatus))
                {
                    var allowed = OrderStatusTransitions.GetNextStates(order.Status);
                    var allowedText = allowed.Count == 0 ? "없음" : string.Join(", ", allowed);
                    throw new ConflictException(
                        "INVALID_ORDER_STATE",
                        $"'{order.Status}' 상태에서 '{targetStatus}' 상태로 변경할 수 없습니다. (가능한 다음 상태: {allowedText})");
                }

                var now = _timeProvider.GetUtcNow();
                order.Status = targetStatus;
                order.UpdatedAt = now;

                switch (targetStatus)
                {
                    case OrderStatus.Paid:
                        order.PaidAt = now;
                        break;
                    case OrderStatus.Shipped:
                        order.ShippedAt = now;
                        break;
                    case OrderStatus.Completed:
                        order.CompletedAt = now;
                        break;
                }

                await _db.SaveChangesAsync(cancellationToken);
                return OrderResponse.From(order);
            }
            catch (DbUpdateConcurrencyException) when (attempt < ConcurrencyRetry.MaxRetries)
            {
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex) && attempt < ConcurrencyRetry.MaxRetries)
            {
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                _db.ChangeTracker.Clear();
                throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 주문을 먼저 변경했습니다. 다시 시도해 주세요.");
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex))
            {
                _db.ChangeTracker.Clear();
                throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 주문을 먼저 변경했습니다. 다시 시도해 주세요.");
            }
        }

        throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 주문을 먼저 변경했습니다. 다시 시도해 주세요.");
    }

    private async Task<PagedResult<OrderResponse>> QueryOrdersAsync(int? userId, OrderQueryParameters parameters, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, parameters.Page);
        var pageSize = Math.Clamp(parameters.PageSize, 1, 100);

        var query = _db.Orders.AsNoTracking().AsQueryable();

        if (userId.HasValue)
        {
            query = query.Where(o => o.UserId == userId.Value);
        }

        if (parameters.Status.HasValue)
        {
            query = query.Where(o => o.Status == parameters.Status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var orders = await query
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(OrderProjection)
            .ToListAsync(cancellationToken);

        return new PagedResult<OrderResponse>
        {
            Items = orders,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    /// <summary>주문과 항목을 DTO로 바로 프로젝션한다(목록 조회 시 N+1 방지).</summary>
    private static System.Linq.Expressions.Expression<Func<Order, OrderResponse>> OrderProjection => o => new OrderResponse
    {
        Id = o.Id,
        OrderNumber = o.OrderNumber,
        UserId = o.UserId,
        Status = o.Status,
        TotalAmount = o.TotalAmount,
        CancelReason = o.CancelReason,
        Version = o.Version,
        CreatedAt = o.CreatedAt,
        UpdatedAt = o.UpdatedAt,
        PaidAt = o.PaidAt,
        ShippedAt = o.ShippedAt,
        CompletedAt = o.CompletedAt,
        CancelledAt = o.CancelledAt,
        Items = o.Items.Select(i => new OrderItemResponse
        {
            ProductId = i.ProductId,
            ProductSku = i.ProductSku,
            ProductName = i.ProductName,
            UnitPrice = i.UnitPrice,
            Quantity = i.Quantity,
            LineTotal = i.UnitPrice * i.Quantity
        }).ToList()
    };

    /// <summary>취소된 주문 항목 수량만큼 상품 재고를 복구한다.</summary>
    private async Task RestoreStockAsync(Order order, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _db.Products
            .Where(p => productIds.Contains(p.Id))
            .ToListAsync(cancellationToken);

        foreach (var item in order.Items)
        {
            var product = products.FirstOrDefault(p => p.Id == item.ProductId);
            if (product is null)
            {
                continue; // 상품이 물리적으로 삭제된 예외 상황에서도 주문 취소 자체는 가능해야 한다.
            }

            product.Stock += item.Quantity;
            product.UpdatedAt = now;
        }
    }

    private static string GenerateOrderNumber(DateTimeOffset now)
        => $"ORD-{now:yyyyMMdd}-{Guid.NewGuid():N}"[..21].ToUpperInvariant();
}

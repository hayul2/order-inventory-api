using Microsoft.EntityFrameworkCore;
using OrderInventoryApi.Common.Exceptions;
using OrderInventoryApi.Domain.Enums;
using OrderInventoryApi.Dtos.Orders;
using OrderInventoryApi.Services;
using OrderInventoryApi.Tests.Support;
using Xunit;

namespace OrderInventoryApi.Tests.Services;

public class OrderServiceTests
{
    private static OrderService CreateService(SqliteTestContext ctx, TimeProvider timeProvider)
        => new(ctx.CreateContext(), timeProvider);

    private static CreateOrderRequest OrderOf(params (int ProductId, int Quantity)[] lines)
        => new()
        {
            Items = lines.Select(l => new OrderItemRequest { ProductId = l.ProductId, Quantity = l.Quantity }).ToList()
        };

    [Fact]
    public async Task CreateOrderAsync_ShouldDeductStock_CalculateTotal_AndCreatePendingOrder()
    {
        await using var ctx = new SqliteTestContext();
        int userId, keyboardId, mouseId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            keyboardId = (await TestData.AddProductAsync(seedDb, "SKU-KB-001", "키보드", price: 89_000, stock: 10)).Id;
            mouseId = (await TestData.AddProductAsync(seedDb, "SKU-MS-002", "마우스", price: 45_000, stock: 5)).Id;
        }

        var timeProvider = new FixedTimeProvider();
        var service = CreateService(ctx, timeProvider);

        var created = await service.CreateOrderAsync(userId, OrderOf((keyboardId, 2), (mouseId, 3)));

        Assert.True(created.Id > 0);
        Assert.Equal(userId, created.UserId);
        Assert.Equal(OrderStatus.Pending, created.Status);
        Assert.StartsWith("ORD-", created.OrderNumber);
        Assert.Equal(89_000 * 2 + 45_000 * 3, created.TotalAmount); // 313,000원
        Assert.Equal(2, created.Items.Count);
        Assert.All(created.Items, i => Assert.Equal(i.UnitPrice * i.Quantity, i.LineTotal));
        Assert.Equal(TestData.BaseTime, created.CreatedAt);

        await using var verifyDb = ctx.CreateContext();
        var keyboard = await verifyDb.Products.SingleAsync(p => p.Id == keyboardId);
        var mouse = await verifyDb.Products.SingleAsync(p => p.Id == mouseId);
        Assert.Equal(8, keyboard.Stock);
        Assert.Equal(2, mouse.Stock);
        Assert.Equal(1, keyboard.Version); // 낙관적 동시성 토큰 증가
        Assert.Equal(1, mouse.Version);

        var savedOrder = await verifyDb.Orders.Include(o => o.Items).SingleAsync(o => o.Id == created.Id);
        Assert.Equal(OrderStatus.Pending, savedOrder.Status);
        Assert.Equal("키보드", savedOrder.Items.Single(i => i.ProductId == keyboardId).ProductName);
    }

    [Fact]
    public async Task CreateOrderAsync_ShouldMergeDuplicateProductLines()
    {
        await using var ctx = new SqliteTestContext();
        int userId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 10, price: 5_000)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());
        var created = await service.CreateOrderAsync(userId, OrderOf((productId, 1), (productId, 2)));

        var item = Assert.Single(created.Items);
        Assert.Equal(3, item.Quantity);
        Assert.Equal(15_000, created.TotalAmount);

        await using var verifyDb = ctx.CreateContext();
        Assert.Equal(7, (await verifyDb.Products.SingleAsync(p => p.Id == productId)).Stock);
    }

    [Fact]
    public async Task CreateOrderAsync_WhenInsufficientStock_ShouldThrowConflict_AndPersistNothing()
    {
        await using var ctx = new SqliteTestContext();
        int userId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 2)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());

        var ex = await Assert.ThrowsAsync<ConflictException>(() => service.CreateOrderAsync(userId, OrderOf((productId, 3))));
        Assert.Equal("INSUFFICIENT_STOCK", ex.ErrorCode);
        Assert.Equal(409, ex.StatusCode);

        await using var verifyDb = ctx.CreateContext();
        Assert.Equal(2, (await verifyDb.Products.SingleAsync(p => p.Id == productId)).Stock);
        Assert.Equal(0, await verifyDb.Orders.CountAsync());
    }

    [Fact]
    public async Task CreateOrderAsync_WhenProductInactive_ShouldThrowConflict()
    {
        await using var ctx = new SqliteTestContext();
        int userId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 10, isActive: false)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());

        var ex = await Assert.ThrowsAsync<ConflictException>(() => service.CreateOrderAsync(userId, OrderOf((productId, 1))));
        Assert.Equal("PRODUCT_INACTIVE", ex.ErrorCode);
    }

    [Fact]
    public async Task CreateOrderAsync_WhenProductMissing_ShouldThrowNotFound()
    {
        await using var ctx = new SqliteTestContext();
        int userId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());

        var ex = await Assert.ThrowsAsync<NotFoundException>(() => service.CreateOrderAsync(userId, OrderOf((12345, 1))));
        Assert.Equal("PRODUCT_NOT_FOUND", ex.ErrorCode);
    }

    [Fact]
    public async Task CancelOrderAsync_WhenPending_ShouldRestoreStock_AndMarkCancelled()
    {
        await using var ctx = new SqliteTestContext();
        int userId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 10, price: 8_000)).Id;
        }

        var timeProvider = new FixedTimeProvider();
        var service = CreateService(ctx, timeProvider);

        var order = await service.CreateOrderAsync(userId, OrderOf((productId, 3)));

        timeProvider.UtcNow = timeProvider.UtcNow.AddMinutes(5);
        var cancelled = await service.CancelOrderAsync(order.Id, userId, isAdmin: false, reason: "단순 변심");

        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        Assert.Equal("단순 변심", cancelled.CancelReason);
        Assert.Equal(timeProvider.UtcNow, cancelled.CancelledAt);

        await using var verifyDb = ctx.CreateContext();
        var product = await verifyDb.Products.SingleAsync(p => p.Id == productId);
        Assert.Equal(10, product.Stock); // 차감했던 3개 복구
        Assert.Equal(2, product.Version); // 차감(1) + 복구(2)
    }

    [Fact]
    public async Task CancelOrderAsync_WhenPaid_ShouldRestoreStock()
    {
        await using var ctx = new SqliteTestContext();
        int userId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 5)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());
        var order = await service.CreateOrderAsync(userId, OrderOf((productId, 2)));
        await service.UpdateStatusAsync(order.Id, OrderStatus.Paid, null);

        var cancelled = await service.CancelOrderAsync(order.Id, userId, isAdmin: false, reason: null);

        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        await using var verifyDb = ctx.CreateContext();
        Assert.Equal(5, (await verifyDb.Products.SingleAsync(p => p.Id == productId)).Stock);
    }

    [Fact]
    public async Task CancelOrderAsync_WhenShipped_ShouldThrowConflict_AndKeepStock()
    {
        await using var ctx = new SqliteTestContext();
        int userId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 5)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());
        var order = await service.CreateOrderAsync(userId, OrderOf((productId, 2)));
        await service.UpdateStatusAsync(order.Id, OrderStatus.Paid, null);
        await service.UpdateStatusAsync(order.Id, OrderStatus.Shipped, null);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => service.CancelOrderAsync(order.Id, userId, isAdmin: false, reason: "취소 시도"));
        Assert.Equal("INVALID_ORDER_STATE", ex.ErrorCode);

        await using var verifyDb = ctx.CreateContext();
        Assert.Equal(3, (await verifyDb.Products.SingleAsync(p => p.Id == productId)).Stock);
        Assert.Equal(OrderStatus.Shipped, (await verifyDb.Orders.SingleAsync(o => o.Id == order.Id)).Status);
    }

    [Fact]
    public async Task CancelOrderAsync_WhenOtherUsersOrder_ShouldThrowForbidden()
    {
        await using var ctx = new SqliteTestContext();
        int ownerId, otherUserId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            ownerId = (await TestData.AddUserAsync(seedDb, "owner@test.local")).Id;
            otherUserId = (await TestData.AddUserAsync(seedDb, "other@test.local")).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 5)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());
        var order = await service.CreateOrderAsync(ownerId, OrderOf((productId, 1)));

        var ex = await Assert.ThrowsAsync<ForbiddenException>(() => service.CancelOrderAsync(order.Id, otherUserId, isAdmin: false, reason: null));
        Assert.Equal("ORDER_ACCESS_DENIED", ex.ErrorCode);

        var forbiddenEx = await Assert.ThrowsAsync<ForbiddenException>(() => service.GetOrderByIdAsync(order.Id, otherUserId, isAdmin: false));
        Assert.Equal("ORDER_ACCESS_DENIED", forbiddenEx.ErrorCode);

        await using var verifyDb = ctx.CreateContext();
        Assert.Equal(4, (await verifyDb.Products.SingleAsync(p => p.Id == productId)).Stock);
    }

    [Fact]
    public async Task CancelOrderAsync_WhenAlreadyCancelled_ShouldThrowConflict_AndNotDoubleRestoreStock()
    {
        await using var ctx = new SqliteTestContext();
        int userId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 10)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());
        var order = await service.CreateOrderAsync(userId, OrderOf((productId, 4)));
        await service.CancelOrderAsync(order.Id, userId, isAdmin: false, reason: null);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => service.CancelOrderAsync(order.Id, userId, isAdmin: false, reason: null));
        Assert.Equal("ORDER_ALREADY_CANCELLED", ex.ErrorCode);

        await using var verifyDb = ctx.CreateContext();
        Assert.Equal(10, (await verifyDb.Products.SingleAsync(p => p.Id == productId)).Stock);
    }

    [Fact]
    public async Task UpdateStatusAsync_ShouldFollowStateMachine_AndSetTimestamps()
    {
        await using var ctx = new SqliteTestContext();
        int userId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 10)).Id;
        }

        var timeProvider = new FixedTimeProvider();
        var service = CreateService(ctx, timeProvider);
        var order = await service.CreateOrderAsync(userId, OrderOf((productId, 1)));

        timeProvider.UtcNow = timeProvider.UtcNow.AddMinutes(1);
        var paid = await service.UpdateStatusAsync(order.Id, OrderStatus.Paid, null);
        Assert.Equal(OrderStatus.Paid, paid.Status);
        Assert.Equal(timeProvider.UtcNow, paid.PaidAt);

        timeProvider.UtcNow = timeProvider.UtcNow.AddMinutes(1);
        var shipped = await service.UpdateStatusAsync(order.Id, OrderStatus.Shipped, null);
        Assert.Equal(OrderStatus.Shipped, shipped.Status);
        Assert.Equal(timeProvider.UtcNow, shipped.ShippedAt);

        timeProvider.UtcNow = timeProvider.UtcNow.AddMinutes(1);
        var completed = await service.UpdateStatusAsync(order.Id, OrderStatus.Completed, null);
        Assert.Equal(OrderStatus.Completed, completed.Status);
        Assert.Equal(timeProvider.UtcNow, completed.CompletedAt);

        // 완료된 주문은 더 이상 어떤 상태로도 전이할 수 없다.
        var ex = await Assert.ThrowsAsync<ConflictException>(() => service.UpdateStatusAsync(order.Id, OrderStatus.Cancelled, null));
        Assert.Equal("INVALID_ORDER_STATE", ex.ErrorCode);
    }

    [Fact]
    public async Task UpdateStatusAsync_WhenTransitionIsInvalid_ShouldThrowConflict()
    {
        await using var ctx = new SqliteTestContext();
        int userId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 10)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());
        var order = await service.CreateOrderAsync(userId, OrderOf((productId, 1)));

        // Pending → Shipped 건너뛰기 불가
        var skipEx = await Assert.ThrowsAsync<ConflictException>(() => service.UpdateStatusAsync(order.Id, OrderStatus.Shipped, null));
        Assert.Equal("INVALID_ORDER_STATE", skipEx.ErrorCode);

        // Pending → Pending 변경은 400
        var pendingEx = await Assert.ThrowsAsync<BadRequestException>(() => service.UpdateStatusAsync(order.Id, OrderStatus.Pending, null));
        Assert.Equal("INVALID_TARGET_STATUS", pendingEx.ErrorCode);
    }

    [Fact]
    public async Task UpdateStatusAsync_WithSameStatus_ShouldBeIdempotent()
    {
        await using var ctx = new SqliteTestContext();
        int userId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 10)).Id;
        }

        var timeProvider = new FixedTimeProvider();
        var service = CreateService(ctx, timeProvider);
        var order = await service.CreateOrderAsync(userId, OrderOf((productId, 1)));

        var paid = await service.UpdateStatusAsync(order.Id, OrderStatus.Paid, null);
        timeProvider.UtcNow = timeProvider.UtcNow.AddMinutes(10);
        var paidAgain = await service.UpdateStatusAsync(order.Id, OrderStatus.Paid, null);

        Assert.Equal(OrderStatus.Paid, paidAgain.Status);
        Assert.Equal(paid.PaidAt, paidAgain.PaidAt); // 시각/변경 없음
        Assert.Equal(paid.UpdatedAt, paidAgain.UpdatedAt);
    }

    [Fact]
    public async Task UpdateStatusAsync_WhenTargetIsCancelled_ShouldRestoreStock()
    {
        await using var ctx = new SqliteTestContext();
        int userId, productId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb)).Id;
            productId = (await TestData.AddProductAsync(seedDb, stock: 10)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());
        var order = await service.CreateOrderAsync(userId, OrderOf((productId, 2)));

        var cancelled = await service.UpdateStatusAsync(order.Id, OrderStatus.Cancelled, "관리자 취소");

        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        Assert.Equal("관리자 취소", cancelled.CancelReason);
        Assert.NotNull(cancelled.CancelledAt);

        await using var verifyDb = ctx.CreateContext();
        Assert.Equal(10, (await verifyDb.Products.SingleAsync(p => p.Id == productId)).Stock);
    }
}

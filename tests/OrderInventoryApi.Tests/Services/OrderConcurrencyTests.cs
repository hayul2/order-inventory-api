using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OrderInventoryApi.Common.Exceptions;
using OrderInventoryApi.Data;
using OrderInventoryApi.Dtos.Orders;
using OrderInventoryApi.Dtos.Products;
using OrderInventoryApi.Services;
using OrderInventoryApi.Tests.Support;
using Xunit;

namespace OrderInventoryApi.Tests.Services;

/// <summary>
/// 여러 DbContext(요청)가 동시에 같은 상품 재고를 차감하는 상황을 실제 SQLite 파일 DB로 검증한다.
/// 핵심 불변식: 성공한 주문 수 == 차감된 재고 수, 최종 재고 &gt;= 0 (초과 판매 0건).
/// </summary>
public class OrderConcurrencyTests
{
    [Fact]
    public async Task ConcurrentOrders_ShouldNeverOversell_AndRemainingRequestsGetConflict()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"orderinv_conc_{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={dbPath};Default Timeout=30;Pooling=False")
            .Options;

        try
        {
            const int initialStock = 5;
            const int concurrentRequests = 12;
            int userId, productId;

            await using (var setup = new AppDbContext(options))
            {
                await setup.Database.EnsureCreatedAsync();
                await setup.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
                userId = (await TestData.AddUserAsync(setup)).Id;
                productId = (await TestData.AddProductAsync(setup, stock: initialStock, price: 10_000)).Id;
            }

            var timeProvider = new FixedTimeProvider();

            var results = await Task.WhenAll(Enumerable.Range(0, concurrentRequests).Select(async _ =>
            {
                await using var db = new AppDbContext(options);
                var service = new OrderService(db, timeProvider);
                try
                {
                    await service.CreateOrderAsync(userId, new CreateOrderRequest
                    {
                        Items = new List<OrderItemRequest> { new() { ProductId = productId, Quantity = 1 } }
                    });
                    return "success";
                }
                catch (ConflictException ex)
                {
                    Assert.True(ex.ErrorCode is "INSUFFICIENT_STOCK" or "CONCURRENCY_CONFLICT", $"예상치 못한 오류 코드: {ex.ErrorCode}");
                    return "conflict";
                }
            }));

            var successCount = results.Count(r => r == "success");
            var conflictCount = results.Count(r => r == "conflict");

            Assert.Equal(initialStock, successCount);
            Assert.Equal(concurrentRequests - initialStock, conflictCount);

            await using var verify = new AppDbContext(options);
            var product = await verify.Products.SingleAsync(p => p.Id == productId);
            Assert.Equal(0, product.Stock);
            Assert.Equal(initialStock, product.Version);
            Assert.Equal(initialStock, await verify.Orders.CountAsync());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDelete(dbPath);
            TryDelete(dbPath + "-wal");
            TryDelete(dbPath + "-shm");
        }
    }

    [Fact]
    public async Task ConcurrentCancelAndRestock_ShouldKeepStockConsistent()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"orderinv_conc_cancel_{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={dbPath};Default Timeout=30;Pooling=False")
            .Options;

        try
        {
            int userId, productId, orderId;
            await using (var setup = new AppDbContext(options))
            {
                await setup.Database.EnsureCreatedAsync();
                await setup.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
                userId = (await TestData.AddUserAsync(setup)).Id;
                productId = (await TestData.AddProductAsync(setup, stock: 10)).Id;
            }

            var timeProvider = new FixedTimeProvider();
            await using (var orderDb = new AppDbContext(options))
            {
                var orderService = new OrderService(orderDb, timeProvider);
                var order = await orderService.CreateOrderAsync(userId, new CreateOrderRequest
                {
                    Items = new List<OrderItemRequest> { new() { ProductId = productId, Quantity = 4 } }
                });
                orderId = order.Id;
            }

            // 같은 주문에 대해 취소 요청 5건 + 재고 입고 3건(+1씩)이 동시에 들어온다.
            var cancelTasks = Enumerable.Range(0, 5).Select(async _ =>
            {
                await using var db = new AppDbContext(options);
                var service = new OrderService(db, timeProvider);
                try
                {
                    await service.CancelOrderAsync(orderId, userId, isAdmin: false, reason: "동시 취소");
                    return 1; // 취소 성공
                }
                catch (ConflictException)
                {
                    return 0; // 이미 취소됨 등
                }
            });

            var restockTasks = Enumerable.Range(0, 3).Select(async _ =>
            {
                await using var db = new AppDbContext(options);
                var service = new ProductService(db, timeProvider);
                try
                {
                    await service.RestockAsync(productId, new RestockRequest { Quantity = 1 });
                    return 1;
                }
                catch (ConflictException)
                {
                    return 0;
                }
            });

            var all = await Task.WhenAll(cancelTasks.Concat(restockTasks));

            var cancelSuccess = all.Take(5).Sum();

            await using var verify = new AppDbContext(options);
            // 취소는 정확히 1번만 성공해야 한다(재고 이중 복구 금지).
            Assert.Equal(1, cancelSuccess);

            var product = await verify.Products.SingleAsync(p => p.Id == productId);
            var restockSuccess = all.Skip(5).Sum();
            // 최초 10 - 주문 4 + 취소 복구 4 + 입고 성공 수 = 10 + restockSuccess
            Assert.Equal(10 + restockSuccess, product.Stock);
            Assert.True(product.Stock >= 10);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDelete(dbPath);
            TryDelete(dbPath + "-wal");
            TryDelete(dbPath + "-shm");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // 테스트 정리 실패는 무시한다.
        }
    }
}

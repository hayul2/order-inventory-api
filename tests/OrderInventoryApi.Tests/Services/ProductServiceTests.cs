using Microsoft.EntityFrameworkCore;
using OrderInventoryApi.Common.Exceptions;
using OrderInventoryApi.Dtos.Products;
using OrderInventoryApi.Services;
using OrderInventoryApi.Tests.Support;
using Xunit;

namespace OrderInventoryApi.Tests.Services;

public class ProductServiceTests
{
    private static ProductService CreateService(SqliteTestContext ctx, FixedTimeProvider timeProvider)
        => new(ctx.CreateContext(), timeProvider);

    [Fact]
    public async Task CreateAsync_ShouldCreateProduct_AndNormalizeSkuToUppercase()
    {
        await using var ctx = new SqliteTestContext();
        var service = CreateService(ctx, new FixedTimeProvider());

        var created = await service.CreateAsync(new CreateProductRequest
        {
            Sku = "  sku-new-001 ",
            Name = "새 상품",
            Description = "  설명  ",
            Category = "전자기기",
            Price = 19_900,
            Stock = 7
        });

        Assert.True(created.Id > 0);
        Assert.Equal("SKU-NEW-001", created.Sku);
        Assert.Equal("새 상품", created.Name);
        Assert.Equal("설명", created.Description);
        Assert.Equal(19_900, created.Price);
        Assert.Equal(7, created.Stock);
        Assert.True(created.IsActive);
        Assert.Equal(0, created.Version);

        await using var verifyDb = ctx.CreateContext();
        var saved = await verifyDb.Products.SingleAsync();
        Assert.Equal("SKU-NEW-001", saved.Sku);
    }

    [Fact]
    public async Task CreateAsync_WithDuplicateSku_ShouldThrowConflict()
    {
        await using var ctx = new SqliteTestContext();
        await using (var seedDb = ctx.CreateContext())
        {
            await TestData.AddProductAsync(seedDb, sku: "SKU-DUP-001");
        }

        var service = CreateService(ctx, new FixedTimeProvider());

        var ex = await Assert.ThrowsAsync<ConflictException>(() => service.CreateAsync(new CreateProductRequest
        {
            Sku = "sku-dup-001",
            Name = "중복 SKU 상품",
            Category = "테스트",
            Price = 1_000,
            Stock = 1
        }));

        Assert.Equal("SKU_ALREADY_EXISTS", ex.ErrorCode);
        Assert.Equal(409, ex.StatusCode);
    }

    [Fact]
    public async Task GetProductsAsync_ShouldFilterBySearchCategoryAndPrice_AndPaginate()
    {
        await using var ctx = new SqliteTestContext();
        await using (var seedDb = ctx.CreateContext())
        {
            await TestData.AddProductAsync(seedDb, "SKU-KB-001", "기계식 키보드", "전자기기", 89_000, 10);
            await TestData.AddProductAsync(seedDb, "SKU-MS-002", "무선 마우스", "전자기기", 45_000, 20);
            await TestData.AddProductAsync(seedDb, "SKU-CP-003", "보온 텀블러", "생활용품", 18_900, 30);
            await TestData.AddProductAsync(seedDb, "SKU-CH-004", "메쉬 의자", "가구", 249_000, 5);
        }

        await using var db = ctx.CreateContext();
        var service = new ProductService(db, new FixedTimeProvider());

        // 검색어(상품명 부분 일치)
        var searchResult = await service.GetProductsAsync(new ProductQueryParameters { Search = "키보드" }, isAdmin: false);
        Assert.Equal(1, searchResult.TotalCount);
        Assert.Equal("기계식 키보드", searchResult.Items[0].Name);

        // 카테고리 필터
        var categoryResult = await service.GetProductsAsync(new ProductQueryParameters { Category = "전자기기" }, isAdmin: false);
        Assert.Equal(2, categoryResult.TotalCount);

        // 가격 범위 필터 + 가격 오름차순 정렬
        var priceResult = await service.GetProductsAsync(new ProductQueryParameters { MinPrice = 20_000, MaxPrice = 100_000, Sort = "price_asc" }, isAdmin: false);
        Assert.Equal(2, priceResult.TotalCount);
        Assert.Equal(45_000, priceResult.Items[0].Price);
        Assert.Equal(89_000, priceResult.Items[1].Price);

        // 페이지네이션
        var pageResult = await service.GetProductsAsync(new ProductQueryParameters { Page = 2, PageSize = 3, Sort = "price_asc" }, isAdmin: false);
        Assert.Equal(4, pageResult.TotalCount);
        Assert.Equal(2, pageResult.TotalPages);
        Assert.Single(pageResult.Items);
        Assert.Equal(249_000, pageResult.Items[0].Price);
    }

    [Fact]
    public async Task DeactivateAsync_ShouldHideProductFromCustomers_ButKeepVisibleToAdmin()
    {
        await using var ctx = new SqliteTestContext();
        int productId;
        await using (var seedDb = ctx.CreateContext())
        {
            productId = (await TestData.AddProductAsync(seedDb, stock: 5)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());
        await service.DeactivateAsync(productId);

        // 고객: 단건/목록 모두 조회 불가(404)
        var customerEx = await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(productId, isAdmin: false));
        Assert.Equal("PRODUCT_NOT_FOUND", customerEx.ErrorCode);

        var customerList = await service.GetProductsAsync(new ProductQueryParameters(), isAdmin: false);
        Assert.Equal(0, customerList.TotalCount);

        // 관리자: includeInactive=true로 조회 가능
        var adminView = await service.GetByIdAsync(productId, isAdmin: true);
        Assert.False(adminView.IsActive);

        var adminList = await service.GetProductsAsync(new ProductQueryParameters { IncludeInactive = true }, isAdmin: true);
        Assert.Equal(1, adminList.TotalCount);
    }

    [Fact]
    public async Task UpdateAsync_ShouldUpdateFields_AndIncrementConcurrencyVersion()
    {
        await using var ctx = new SqliteTestContext();
        int productId;
        await using (var seedDb = ctx.CreateContext())
        {
            productId = (await TestData.AddProductAsync(seedDb, sku: "SKU-OLD-001", price: 10_000)).Id;
        }

        var timeProvider = new FixedTimeProvider();
        timeProvider.UtcNow = TestData.BaseTime.AddHours(1);
        var service = CreateService(ctx, timeProvider);

        var updated = await service.UpdateAsync(productId, new UpdateProductRequest
        {
            Sku = "sku-new-001",
            Name = "수정된 상품",
            Description = "새 설명",
            Category = "카테고리B",
            Price = 12_500
        });

        Assert.Equal("SKU-NEW-001", updated.Sku);
        Assert.Equal("수정된 상품", updated.Name);
        Assert.Equal(12_500, updated.Price);
        Assert.Equal(1, updated.Version);
        Assert.Equal(TestData.BaseTime.AddHours(1), updated.UpdatedAt);
    }

    [Fact]
    public async Task RestockAsync_ShouldIncreaseStock_AndIncrementConcurrencyVersion()
    {
        await using var ctx = new SqliteTestContext();
        int productId;
        await using (var seedDb = ctx.CreateContext())
        {
            productId = (await TestData.AddProductAsync(seedDb, stock: 3)).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());
        var restocked = await service.RestockAsync(productId, new RestockRequest { Quantity = 17 });

        Assert.Equal(20, restocked.Stock);
        Assert.Equal(1, restocked.Version);
    }

    [Fact]
    public async Task GetByIdAsync_WhenProductDoesNotExist_ShouldThrowNotFound()
    {
        await using var ctx = new SqliteTestContext();
        var service = CreateService(ctx, new FixedTimeProvider());

        var ex = await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(999, isAdmin: true));
        Assert.Equal("PRODUCT_NOT_FOUND", ex.ErrorCode);
    }
}

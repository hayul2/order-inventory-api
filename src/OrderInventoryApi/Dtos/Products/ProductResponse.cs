using OrderInventoryApi.Domain.Entities;

namespace OrderInventoryApi.Dtos.Products;

/// <summary>상품 응답</summary>
public class ProductResponse
{
    public int Id { get; set; }

    public string Sku { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Category { get; set; } = string.Empty;

    /// <summary>판매 단가(원)</summary>
    public long Price { get; set; }

    /// <summary>현재 재고 수량</summary>
    public int Stock { get; set; }

    public bool IsActive { get; set; }

    public bool InStock => IsActive && Stock > 0;

    /// <summary>낙관적 동시성 버전(변경 추적용)</summary>
    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static ProductResponse From(Product product) => new()
    {
        Id = product.Id,
        Sku = product.Sku,
        Name = product.Name,
        Description = product.Description,
        Category = product.Category,
        Price = product.Price,
        Stock = product.Stock,
        IsActive = product.IsActive,
        Version = product.Version,
        CreatedAt = product.CreatedAt,
        UpdatedAt = product.UpdatedAt
    };
}

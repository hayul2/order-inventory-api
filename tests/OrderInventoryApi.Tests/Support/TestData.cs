using OrderInventoryApi.Data;
using OrderInventoryApi.Domain.Entities;
using OrderInventoryApi.Domain.Enums;
using OrderInventoryApi.Security;

namespace OrderInventoryApi.Tests.Support;

/// <summary>테스트 픽스처 데이터 생성 헬퍼</summary>
public static class TestData
{
    public static readonly DateTimeOffset BaseTime = new(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);

    public static async Task<Product> AddProductAsync(
        AppDbContext db,
        string sku = "SKU-TEST-001",
        string name = "테스트 상품",
        string category = "테스트",
        long price = 10_000,
        int stock = 10,
        bool isActive = true)
    {
        var product = new Product
        {
            Sku = sku,
            Name = name,
            Description = $"{name} 설명",
            Category = category,
            Price = price,
            Stock = stock,
            IsActive = isActive,
            Version = 0,
            CreatedAt = BaseTime,
            UpdatedAt = BaseTime
        };

        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }

    public static async Task<User> AddUserAsync(
        AppDbContext db,
        string email = "user@test.local",
        UserRole role = UserRole.Customer,
        string name = "테스터",
        string password = "Password123")
    {
        var user = new User
        {
            Email = email,
            Name = name,
            PasswordHash = new Pbkdf2PasswordHasher().Hash(password),
            Role = role,
            CreatedAt = BaseTime
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }
}

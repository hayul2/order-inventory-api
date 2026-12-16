using Microsoft.EntityFrameworkCore;
using OrderInventoryApi.Domain.Entities;
using OrderInventoryApi.Domain.Enums;
using OrderInventoryApi.Security;

namespace OrderInventoryApi.Data;

/// <summary>
/// 애플리케이션 기동 시 SQLite 스키마를 생성하고 데모용 시드 데이터를 넣는다.
/// 여러 번 실행해도 안전하도록(idempotent) 데이터가 없을 때만 삽입한다.
/// </summary>
public static class DbInitializer
{
    public const string AdminEmail = "admin@orderinventory.local";
    public const string AdminPassword = "Admin1234!";
    public const string CustomerEmail = "customer@orderinventory.local";
    public const string CustomerPassword = "Customer1234!";

    public static async Task InitializeAsync(AppDbContext db, IPasswordHasher passwordHasher, TimeProvider timeProvider, CancellationToken cancellationToken = default)
    {
        await db.Database.EnsureCreatedAsync(cancellationToken);

        // SQLite 파일 DB는 WAL 모드로 두면 읽기와 쓰기 동시성이 좋아진다(메모리 DB에서는 무시됨).
        try
        {
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
        }
        catch (Exception)
        {
            // WAL을 지원하지 않는 환경(인메모리 DB 등)은 기본 모드로 동작하면 충분하다.
        }

        var now = timeProvider.GetUtcNow();

        if (!await db.Users.AnyAsync(cancellationToken))
        {
            db.Users.AddRange(
                new User
                {
                    Email = AdminEmail,
                    Name = "관리자",
                    PasswordHash = passwordHasher.Hash(AdminPassword),
                    Role = UserRole.Admin,
                    CreatedAt = now
                },
                new User
                {
                    Email = CustomerEmail,
                    Name = "홍길동",
                    PasswordHash = passwordHasher.Hash(CustomerPassword),
                    Role = UserRole.Customer,
                    CreatedAt = now
                });
            await db.SaveChangesAsync(cancellationToken);
        }

        if (!await db.Products.AnyAsync(cancellationToken))
        {
            var products = new[]
            {
                NewProduct("SKU-MECH-001", "기계식 키보드 청축", "전자기기", 89000, 50, "타건감이 선명한 청축 기계식 키보드(104키, 유선).", now),
                NewProduct("SKU-MOUSE-002", "무선 게이밍 마우스", "전자기기", 45000, 120, "최대 16,000 DPI, 70시간 배터리 무선 마우스.", now),
                NewProduct("SKU-MON-003", "27인치 QHD 모니터", "전자기기", 329000, 15, "2560x1440 해상도, 165Hz 주사율 IPS 모니터.", now),
                NewProduct("SKU-CUP-004", "스테인리스 보온 텀블러", "생활용품", 18900, 200, "보냉·보온 6시간 유지, 500ml 스테인리스 텀블러.", now),
                NewProduct("SKU-CHR-005", "인체공학 메쉬 의자", "가구", 249000, 8, "허리받침 조절이 가능한 통풍 메쉬 사무용 의자.", now),
                NewProduct("SKU-USB-006", "8포트 USB-C 허브", "전자기기", 39000, 75, "HDMI 4K, PD 100W 충전을 지원하는 멀티 허브.", now),
                NewProduct("SKU-NOTE-007", "무선 노트 A5", "문구", 3500, 500, "방선 처리된 200페이지 A5 무선 노트.", now),
                NewProduct("SKU-LAMP-008", "LED 데스크 스탠드", "가구", 29900, 0, "3단계 색온도 조절, 무단계 밝기 조절 LED 스탠드(품절 예시).", now),
                NewProduct("SKU-BAG-009", "노트북 백팩 16인치", "가방", 59000, 30, "생활 방수 소재, 16인치 노트북 수납 가능한 백팩.", now),
                NewProduct("SKU-PAD-010", "마우스 장패드", "전자기기", 12900, 300, "900x400mm 대형 방수 코팅 장패드.", now)
            };

            db.Products.AddRange(products);
            await db.SaveChangesAsync(cancellationToken);
        }

        // 데모용 주문 1건(Pending) — 고객 계정에서 주문 목록을 바로 확인할 수 있도록 시드한다.
        if (!await db.Orders.AnyAsync(cancellationToken))
        {
            var customer = await db.Users.SingleAsync(u => u.Email == CustomerEmail, cancellationToken);
            var keyboard = await db.Products.SingleAsync(p => p.Sku == "SKU-MECH-001", cancellationToken);
            var mouse = await db.Products.SingleAsync(p => p.Sku == "SKU-MOUSE-002", cancellationToken);

            var order = new Order
            {
                OrderNumber = "ORD-SEED-0001",
                UserId = customer.Id,
                Status = OrderStatus.Pending,
                CreatedAt = now,
                UpdatedAt = now,
                Items =
                {
                    new OrderItem
                    {
                        ProductId = keyboard.Id,
                        ProductName = keyboard.Name,
                        ProductSku = keyboard.Sku,
                        UnitPrice = keyboard.Price,
                        Quantity = 1
                    },
                    new OrderItem
                    {
                        ProductId = mouse.Id,
                        ProductName = mouse.Name,
                        ProductSku = mouse.Sku,
                        UnitPrice = mouse.Price,
                        Quantity = 2
                    }
                }
            };
            order.TotalAmount = order.Items.Sum(i => i.UnitPrice * i.Quantity);

            // 시드 상품 재고는 "시드 주문 반영 후" 재고로 간주하므로 재고를 추가 차감하지 않는다.
            db.Orders.Add(order);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static Product NewProduct(string sku, string name, string category, long price, int stock, string description, DateTimeOffset now)
        => new()
        {
            Sku = sku,
            Name = name,
            Category = category,
            Price = price,
            Stock = stock,
            Description = description,
            IsActive = true,
            Version = 0,
            CreatedAt = now,
            UpdatedAt = now
        };
}

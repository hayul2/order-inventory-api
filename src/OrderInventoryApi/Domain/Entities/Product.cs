using System.ComponentModel.DataAnnotations;

namespace OrderInventoryApi.Domain.Entities;

/// <summary>판매 상품(재고 포함)</summary>
public class Product
{
    public int Id { get; set; }

    /// <summary>재고 관리 단위 SKU(대문자 정규화, 유니크)</summary>
    public string Sku { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Category { get; set; } = string.Empty;

    /// <summary>판매 단가(원 단위 정수). 금액은 원(KRW) 단위 정수로 관리한다.</summary>
    public long Price { get; set; }

    /// <summary>현재 재고 수량. 주문 생성 시 차감, 취소 시 복구된다.</summary>
    public int Stock { get; set; }

    /// <summary>판매 중 여부. 삭제는 소프트 삭제(IsActive=false)로 처리한다.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// 낙관적 동시성 토큰. 수정될 때마다 1씩 증가하며,
    /// UPDATE 문의 WHERE 절에 포함되어 동시에 같은 재고를 차감하는 요청을 충돌(409)로 감지한다.
    /// </summary>
    [ConcurrencyCheck]
    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();
}

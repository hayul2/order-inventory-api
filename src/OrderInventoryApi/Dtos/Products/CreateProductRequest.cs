using System.ComponentModel.DataAnnotations;

namespace OrderInventoryApi.Dtos.Products;

/// <summary>상품 등록 요청(관리자)</summary>
public class CreateProductRequest
{
    /// <summary>재고 관리 단위 SKU(영문/숫자/하이픈, 유니크)</summary>
    [Required(ErrorMessage = "SKU는 필수입니다.")]
    [StringLength(50, MinimumLength = 2)]
    [RegularExpression("^[A-Za-z0-9-]+$", ErrorMessage = "SKU는 영문, 숫자, 하이픈(-)만 사용할 수 있습니다.")]
    public string Sku { get; set; } = string.Empty;

    /// <summary>상품명</summary>
    [Required(ErrorMessage = "상품명은 필수입니다.")]
    [StringLength(200, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    /// <summary>상품 설명</summary>
    [StringLength(2000)]
    public string? Description { get; set; }

    /// <summary>카테고리</summary>
    [Required(ErrorMessage = "카테고리는 필수입니다.")]
    [StringLength(100, MinimumLength = 1)]
    public string Category { get; set; } = string.Empty;

    /// <summary>판매 단가(원, 0 이상)</summary>
    [Range(0, 100_000_000, ErrorMessage = "가격은 0원 이상 1억 원 이하여야 합니다.")]
    public long Price { get; set; }

    /// <summary>초기 재고 수량</summary>
    [Range(0, 1_000_000, ErrorMessage = "재고는 0 이상 1,000,000 이하여야 합니다.")]
    public int Stock { get; set; }
}

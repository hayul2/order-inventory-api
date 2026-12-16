namespace OrderInventoryApi.Dtos.Products;

/// <summary>상품 목록 조회 파라미터</summary>
public class ProductQueryParameters
{
    /// <summary>상품명/SKU/설명 검색어</summary>
    public string? Search { get; set; }

    /// <summary>카테고리 필터</summary>
    public string? Category { get; set; }

    /// <summary>최소 가격(원)</summary>
    public long? MinPrice { get; set; }

    /// <summary>최대 가격(원)</summary>
    public long? MaxPrice { get; set; }

    /// <summary>품절 상품 제외 여부</summary>
    public bool InStockOnly { get; set; }

    /// <summary>정렬 기준: newest(기본), name, price_asc, price_desc, stock</summary>
    public string? Sort { get; set; }

    /// <summary>페이지 번호(1부터 시작)</summary>
    public int Page { get; set; } = 1;

    /// <summary>페이지 크기(1~100, 기본 10)</summary>
    public int PageSize { get; set; } = 10;

    /// <summary>비활성 상품 포함 여부(관리자만 적용)</summary>
    public bool IncludeInactive { get; set; }
}

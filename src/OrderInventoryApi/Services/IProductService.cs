using OrderInventoryApi.Common;
using OrderInventoryApi.Dtos.Products;

namespace OrderInventoryApi.Services;

public interface IProductService
{
    /// <summary>상품 목록을 검색/필터/정렬/페이지네이션하여 조회한다.</summary>
    Task<PagedResult<ProductResponse>> GetProductsAsync(ProductQueryParameters parameters, bool isAdmin, CancellationToken cancellationToken = default);

    /// <summary>상품 단건을 조회한다. 비활성 상품은 관리자만 조회할 수 있다.</summary>
    Task<ProductResponse> GetByIdAsync(int id, bool isAdmin, CancellationToken cancellationToken = default);

    /// <summary>상품을 등록한다(관리자).</summary>
    Task<ProductResponse> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken = default);

    /// <summary>상품 정보를 수정한다(관리자). 재고는 수정하지 않는다.</summary>
    Task<ProductResponse> UpdateAsync(int id, UpdateProductRequest request, CancellationToken cancellationToken = default);

    /// <summary>재고를 입고한다(관리자).</summary>
    Task<ProductResponse> RestockAsync(int id, RestockRequest request, CancellationToken cancellationToken = default);

    /// <summary>상품을 판매 중지(소프트 삭제)한다(관리자).</summary>
    Task DeactivateAsync(int id, CancellationToken cancellationToken = default);
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderInventoryApi.Common;
using OrderInventoryApi.Domain.Enums;
using OrderInventoryApi.Dtos.Products;
using OrderInventoryApi.Services;

namespace OrderInventoryApi.Controllers;

/// <summary>상품 조회(누구나) 및 상품/재고 관리(관리자) API</summary>
[ApiController]
[Route("api/products")]
[Produces("application/json")]
[Tags("Products — 상품·재고")]
public class ProductsController : ControllerBase
{
    private readonly IProductService _productService;

    public ProductsController(IProductService productService)
    {
        _productService = productService;
    }

    /// <summary>상품 목록을 검색·필터·정렬·페이지네이션으로 조회합니다.</summary>
    /// <remarks>
    /// 로그인한 관리자는 includeInactive=true로 판매 중지된 상품까지 조회할 수 있습니다.
    /// sort 값: newest(기본), name, price_asc, price_desc, stock
    /// </remarks>
    /// <response code="200">상품 목록(페이지 결과)</response>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PagedResult<ProductResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<ProductResponse>>> GetProducts([FromQuery] ProductQueryParameters parameters, CancellationToken cancellationToken)
    {
        var result = await _productService.GetProductsAsync(parameters, IsAdmin(), cancellationToken);
        return Ok(result);
    }

    /// <summary>상품 단건을 조회합니다.</summary>
    /// <response code="200">상품 정보</response>
    /// <response code="404">상품 없음 또는 비활성 상품(PRODUCT_NOT_FOUND)</response>
    [HttpGet("{id:int}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ProductResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductResponse>> GetProduct(int id, CancellationToken cancellationToken)
    {
        var result = await _productService.GetByIdAsync(id, IsAdmin(), cancellationToken);
        return Ok(result);
    }

    /// <summary>새 상품을 등록합니다. (관리자 전용)</summary>
    /// <response code="201">상품 등록 성공</response>
    /// <response code="400">입력값 검증 실패</response>
    /// <response code="409">중복 SKU(SKU_ALREADY_EXISTS)</response>
    [HttpPost]
    [Authorize(Roles = nameof(UserRole.Admin))]
    [ProducesResponseType(typeof(ProductResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductResponse>> CreateProduct([FromBody] CreateProductRequest request, CancellationToken cancellationToken)
    {
        var created = await _productService.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetProduct), new { id = created.Id }, created);
    }

    /// <summary>상품 정보(이름·설명·카테고리·가격·SKU)를 수정합니다. 재고는 입고 API로만 변경합니다. (관리자 전용)</summary>
    /// <response code="200">수정된 상품 정보</response>
    /// <response code="400">입력값 검증 실패</response>
    /// <response code="404">상품 없음(PRODUCT_NOT_FOUND)</response>
    /// <response code="409">중복 SKU 또는 동시성 충돌</response>
    [HttpPut("{id:int}")]
    [Authorize(Roles = nameof(UserRole.Admin))]
    [ProducesResponseType(typeof(ProductResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductResponse>> UpdateProduct(int id, [FromBody] UpdateProductRequest request, CancellationToken cancellationToken)
    {
        var updated = await _productService.UpdateAsync(id, request, cancellationToken);
        return Ok(updated);
    }

    /// <summary>재고를 입고합니다(현재 재고에 수량을 더함). (관리자 전용)</summary>
    /// <response code="200">입고 후 상품 정보(증가된 재고 포함)</response>
    /// <response code="400">입고 수량 오류</response>
    /// <response code="404">상품 없음(PRODUCT_NOT_FOUND)</response>
    /// <response code="409">동시성 충돌(CONCURRENCY_CONFLICT)</response>
    [HttpPost("{id:int}/stock")]
    [Authorize(Roles = nameof(UserRole.Admin))]
    [ProducesResponseType(typeof(ProductResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductResponse>> RestockProduct(int id, [FromBody] RestockRequest request, CancellationToken cancellationToken)
    {
        var updated = await _productService.RestockAsync(id, request, cancellationToken);
        return Ok(updated);
    }

    /// <summary>상품을 판매 중지(소프트 삭제)합니다. 기존 주문 내역은 유지됩니다. (관리자 전용)</summary>
    /// <response code="204">판매 중지 완료</response>
    /// <response code="404">상품 없음(PRODUCT_NOT_FOUND)</response>
    [HttpDelete("{id:int}")]
    [Authorize(Roles = nameof(UserRole.Admin))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeactivateProduct(int id, CancellationToken cancellationToken)
    {
        await _productService.DeactivateAsync(id, cancellationToken);
        return NoContent();
    }

    private bool IsAdmin() => User.Identity?.IsAuthenticated == true && User.IsInRole(nameof(UserRole.Admin));
}

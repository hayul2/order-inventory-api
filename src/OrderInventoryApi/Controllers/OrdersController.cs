using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrderInventoryApi.Common;
using OrderInventoryApi.Common.Extensions;
using OrderInventoryApi.Domain.Enums;
using OrderInventoryApi.Dtos.Orders;
using OrderInventoryApi.Services;

namespace OrderInventoryApi.Controllers;

/// <summary>주문 생성·조회·취소(고객) 및 주문 상태 변경(관리자) API</summary>
[ApiController]
[Route("api/orders")]
[Produces("application/json")]
[Tags("Orders — 주문")]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;

    public OrdersController(IOrderService orderService)
    {
        _orderService = orderService;
    }

    /// <summary>새 주문을 생성합니다. (Customer 역할 전용)</summary>
    /// <remarks>
    /// 주문 생성 시 상품 재고가 즉시 차감되며 주문 상태는 Pending입니다.
    /// 여러 요청이 동시에 같은 상품을 주문하면 낙관적 동시성 제어(Version)로 초과 판매를 막고,
    /// 재고가 부족한 요청에는 409 INSUFFICIENT_STOCK을 반환합니다.
    /// </remarks>
    /// <response code="201">주문 생성 성공</response>
    /// <response code="400">입력값 검증 실패(빈 주문 항목, 잘못된 수량 등)</response>
    /// <response code="404">존재하지 않는 상품 포함(PRODUCT_NOT_FOUND)</response>
    /// <response code="409">재고 부족(INSUFFICIENT_STOCK), 판매 중지 상품(PRODUCT_INACTIVE), 동시성 충돌(CONCURRENCY_CONFLICT)</response>
    [HttpPost]
    [Authorize(Roles = nameof(UserRole.Customer))]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderResponse>> CreateOrder([FromBody] CreateOrderRequest request, CancellationToken cancellationToken)
    {
        var created = await _orderService.CreateOrderAsync(User.GetUserId(), request, cancellationToken);
        return CreatedAtAction(nameof(GetOrder), new { id = created.Id }, created);
    }

    /// <summary>내 주문 목록을 최신순으로 조회합니다.</summary>
    /// <response code="200">내 주문 목록(페이지 결과)</response>
    [HttpGet("my")]
    [Authorize]
    [ProducesResponseType(typeof(PagedResult<OrderResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<OrderResponse>>> GetMyOrders([FromQuery] OrderQueryParameters parameters, CancellationToken cancellationToken)
    {
        var result = await _orderService.GetMyOrdersAsync(User.GetUserId(), parameters, cancellationToken);
        return Ok(result);
    }

    /// <summary>전체 주문 목록을 조회합니다. 상태 필터를 지원합니다. (관리자 전용)</summary>
    /// <response code="200">전체 주문 목록(페이지 결과)</response>
    [HttpGet]
    [Authorize(Roles = nameof(UserRole.Admin))]
    [ProducesResponseType(typeof(PagedResult<OrderResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<OrderResponse>>> GetAllOrders([FromQuery] OrderQueryParameters parameters, CancellationToken cancellationToken)
    {
        var result = await _orderService.GetAllOrdersAsync(parameters, cancellationToken);
        return Ok(result);
    }

    /// <summary>주문 단건을 조회합니다. 고객은 본인 주문만, 관리자는 모든 주문을 조회할 수 있습니다.</summary>
    /// <response code="200">주문 정보</response>
    /// <response code="403">다른 사용자의 주문(ORDER_ACCESS_DENIED)</response>
    /// <response code="404">주문 없음(ORDER_NOT_FOUND)</response>
    [HttpGet("{id:int}")]
    [Authorize]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrderResponse>> GetOrder(int id, CancellationToken cancellationToken)
    {
        var result = await _orderService.GetOrderByIdAsync(id, User.GetUserId(), IsAdmin(), cancellationToken);
        return Ok(result);
    }

    /// <summary>주문을 취소하고 차감했던 재고를 복구합니다. (본인 주문 또는 관리자)</summary>
    /// <remarks>
    /// Pending 또는 Paid 상태에서만 취소할 수 있습니다. Shipped(배송 시작) 이후에는 409 INVALID_ORDER_STATE를 반환합니다.
    /// 요청 본문(취소 사유)은 생략할 수 있습니다.
    /// </remarks>
    /// <response code="200">취소된 주문 정보(재고 복구 완료)</response>
    /// <response code="403">다른 사용자의 주문(ORDER_ACCESS_DENIED)</response>
    /// <response code="404">주문 없음(ORDER_NOT_FOUND)</response>
    /// <response code="409">이미 취소됨(ORDER_ALREADY_CANCELLED) 또는 취소 불가 상태(INVALID_ORDER_STATE)</response>
    [HttpPost("{id:int}/cancel")]
    [Authorize]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderResponse>> CancelOrder(
        int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CancelOrderRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await _orderService.CancelOrderAsync(id, User.GetUserId(), IsAdmin(), request?.Reason, cancellationToken);
        return Ok(result);
    }

    /// <summary>주문 상태를 변경합니다. (관리자 전용)</summary>
    /// <remarks>
    /// 상태 전이 규칙: Pending → Paid → Shipped → Completed, Pending/Paid → Cancelled
    /// Cancelled로 변경하면 차감했던 재고가 자동으로 복구됩니다. 이미 같은 상태라면 변경 없이 현재 주문을 반환합니다.
    /// </remarks>
    /// <response code="200">변경된 주문 정보</response>
    /// <response code="400">유효하지 않은 대상 상태(INVALID_TARGET_STATUS)</response>
    /// <response code="404">주문 없음(ORDER_NOT_FOUND)</response>
    /// <response code="409">허용되지 않은 상태 전이(INVALID_ORDER_STATE) 또는 동시성 충돌(CONCURRENCY_CONFLICT)</response>
    [HttpPatch("{id:int}/status")]
    [Authorize(Roles = nameof(UserRole.Admin))]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderResponse>> UpdateOrderStatus(int id, [FromBody] UpdateOrderStatusRequest request, CancellationToken cancellationToken)
    {
        var result = await _orderService.UpdateStatusAsync(id, request.Status!.Value, request.CancelReason, cancellationToken);
        return Ok(result);
    }

    private bool IsAdmin() => User.Identity?.IsAuthenticated == true && User.IsInRole(nameof(UserRole.Admin));
}

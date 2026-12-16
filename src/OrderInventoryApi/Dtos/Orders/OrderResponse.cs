using OrderInventoryApi.Domain.Entities;
using OrderInventoryApi.Domain.Enums;

namespace OrderInventoryApi.Dtos.Orders;

/// <summary>주문 응답</summary>
public class OrderResponse
{
    public int Id { get; set; }

    public string OrderNumber { get; set; } = string.Empty;

    public int UserId { get; set; }

    public OrderStatus Status { get; set; }

    public long TotalAmount { get; set; }

    public string? CancelReason { get; set; }

    /// <summary>주문의 낙관적 동시성 버전</summary>
    public int Version { get; set; }

    public List<OrderItemResponse> Items { get; set; } = new();

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? PaidAt { get; set; }

    public DateTimeOffset? ShippedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }

    public static OrderResponse From(Order order) => new()
    {
        Id = order.Id,
        OrderNumber = order.OrderNumber,
        UserId = order.UserId,
        Status = order.Status,
        TotalAmount = order.TotalAmount,
        CancelReason = order.CancelReason,
        Version = order.Version,
        CreatedAt = order.CreatedAt,
        UpdatedAt = order.UpdatedAt,
        PaidAt = order.PaidAt,
        ShippedAt = order.ShippedAt,
        CompletedAt = order.CompletedAt,
        CancelledAt = order.CancelledAt,
        Items = order.Items.Select(i => new OrderItemResponse
        {
            ProductId = i.ProductId,
            ProductSku = i.ProductSku,
            ProductName = i.ProductName,
            UnitPrice = i.UnitPrice,
            Quantity = i.Quantity,
            LineTotal = i.LineTotal
        }).ToList()
    };
}

namespace OrderInventoryApi.Domain.Enums;

/// <summary>사용자 권한 역할</summary>
public enum UserRole
{
    /// <summary>일반 고객 — 상품 조회, 주문 생성/조회/취소</summary>
    Customer = 1,

    /// <summary>관리자 — 상품 등록/수정/재고 입고, 전체 주문 상태 변경</summary>
    Admin = 2
}

# OrderInventoryApi — 주문·재고 관리 REST API

> **ASP.NET Core 8 + EF Core(SQLite) + JWT + Swagger** 기반 실무형 주문·재고 관리 백엔드 포트폴리오 프로젝트

---

## 1. 프로젝트 소개 및 기획 배경

이커머스의 주문·재고 관리는 **"동시에 여러 고객이 마지막 재고 1개를 주문하면 어떻게 되는가"** 라는 전형적인 동시성 문제를 정면으로 다루는 도메인입니다.
단순 CRUD를 넘어서 **재고 정합성(초과 판매 방지), 주문 상태 머신, 권한 분리, 일관된 오류 응답**을 코드로 증명하는 것을 목표로 했습니다.

| 항목 | 내용 |
| --- | --- |
| 목적 | C# / ASP.NET Core 웹 백엔드 개발자 구직 포트폴리오 대표 프로젝트 |
| 핵심 어필 | 낙관적 동시성 제어(`ConcurrencyCheck` + `WHERE Version = @original`)로 **초과 판매 0건**을 보장하고, 동시 주문 통합 테스트(12개 동시 요청 → 재고 5개 → 정확히 5건 성공 / 7건 409)로 검증 |
| 실행 환경 | 별도 DB 설치 없이 `dotnet run` 한 번으로 기동 (SQLite 파일 자동 생성 + 시드 데이터 포함) |
| API 문서 | Swagger UI (`/swagger`) — 엔드포인트 설명, 요청/응답 예시, JWT Authorize 버튼 제공 |

---

## 2. 기술 스택 및 선정 이유

| 기술 | 버전 | 선정 이유 |
| --- | --- | --- |
| .NET / ASP.NET Core Web API | 8.0 (LTS) | 국내 SI·웹 백엔드 채용 시장에서 널리 쓰이는 C# 생태계. LTS 버전이라 안정적이며 `IExceptionHandler`, `TimeProvider` 등 최신 내장 기능 활용 |
| Entity Framework Core | 8.0.11 | `[ConcurrencyCheck]` 낙관적 동시성 토큰과 트랜잭션 자동화를 표준 패턴으로 제공. 코드 우선(Code-First) 모델로 도메인과 스키마를 한 곳에서 관리 |
| SQLite (`Microsoft.EntityFrameworkCore.Sqlite`) | 8.0.11 | 별도 DB 서버 없이 `dotnet run`만으로 즉시 실행 가능해 면접관/리뷰어의 검증 장벽을 낮춤. 실제 파일 DB로 동시성 통합 테스트 수행 |
| JWT Bearer (`Microsoft.AspNetCore.Authentication.JwtBearer`) | 8.0.11 | 무상태(Stateless) 인증. `Admin` / `Customer` 역할(Role) 클레임으로 API 권한을 분리 |
| Swashbuckle (Swagger / OpenAPI) | 6.9.0 | XML 주석 기반 한국어 API 문서 자동 생성 + Swagger UI Bearer 인증 버튼 지원 |
| xUnit + `WebApplicationFactory` | 2.9.2 / 8.0.11 | 서비스 단위 테스트 + 실제 HTTP 파이프라인 통합 테스트 + 동시 요청 부하 테스트 |
| PBKDF2-HMAC-SHA256 | 내장 (`Rfc2898DeriveBytes`) | 외부 패키지 없이 랜덤 솔트(16바이트)·10만 회 반복·상수 시간 비교로 비밀번호 안전 저장 |

> 외부 인증/결제/메일 서비스 의존성 없이 **로컬에서 100% 재현 가능한** 구조로 구성했습니다.

---

## 3. 시스템 아키텍처

```mermaid
flowchart LR
    subgraph Client["Client"]
        UI["Swagger UI / Postman / Frontend"]
    end

    subgraph API["OrderInventoryApi (ASP.NET Core 8)"]
        MW["ExceptionHandler<br/>ProblemDetails"]
        AUTH["JWT Authentication<br/>Role: Admin / Customer"]
        CTRL["Controllers<br/>Auth · Products · Orders"]
        SVC["Services<br/>AuthService · ProductService · OrderService"]
        DOM["Domain<br/>Entities · Enums · OrderStatusTransitions"]
        DBCTX["AppDbContext<br/>EF Core + Version 동시성 토큰"]
    end

    DB[("SQLite<br/>orderinventory.db")]

    UI --> MW --> AUTH --> CTRL --> SVC --> DBCTX --> DB
    SVC --> DOM
```

### 요청 처리 흐름

```
HTTP 요청
  → JWT 인증/인가 (미들웨어)
  → Controller (DTO 바인딩 · DataAnnotations 검증 · 201/200 응답 상태 코드)
  → Service (비즈니스 규칙 · 동시성 재시도 · 트랜잭션 경계)
  → AppDbContext (EF Core, Product/Order Version 자동 증가)
  → SQLite
  ↓ 예외 발생 시
GlobalExceptionHandler (IExceptionHandler) → RFC 7807 ProblemDetails + code + traceId
```

### 계층 분리 원칙

- **Controller**: HTTP 요청/응답 변환과 권한 확인만 담당. 비즈니스 로직 없음.
- **Service**: 주문/재고/인증 도메인 규칙, 동시성 재시도, 트랜잭션 단위 처리.
- **DbContext**: 영속성과 낙관적 동시성 토큰(`Version`) 자동 증가.
- **DTO 분리**: 요청(`CreateProductRequest`, `CreateOrderRequest` …)과 응답(`ProductResponse`, `OrderResponse` …)을 엔티티와 분리하여 불필요한 필드 노출(비밀번호 해시, 내비게이션 프로퍼티)을 차단.

### 프로젝트 구조

```
order-inventory-api/
├── OrderInventoryApi.sln
├── README.md
├── .gitignore
├── src/OrderInventoryApi/
│   ├── Program.cs                     # DI, JWT, Swagger, 미들웨어 파이프라인
│   ├── appsettings.json               # SQLite 연결 문자열, JWT 설정
│   ├── Controllers/                   # AuthController, ProductsController, OrdersController
│   ├── Services/                      # IAuthService, IProductService, IOrderService + 구현체
│   ├── Data/                          # AppDbContext(동시성 토큰), DbInitializer(시드 데이터)
│   ├── Domain/
│   │   ├── Entities/                  # User, Product, Order, OrderItem
│   │   └── Enums/                     # UserRole, OrderStatus, OrderStatusTransitions(상태 머신)
│   ├── Dtos/                          # Auth / Products / Orders 요청·응답 DTO
│   ├── Security/                      # JwtTokenService, Pbkdf2PasswordHasher, JwtOptions
│   ├── Infrastructure/                # GlobalExceptionHandler (ProblemDetails)
│   └── Common/                        # 예외 타입, ConcurrencyRetry, PagedResult
└── tests/OrderInventoryApi.Tests/
    ├── Services/                      # ProductService / OrderService / AuthService / 동시성 테스트
    ├── Integration/                   # CustomWebApplicationFactory, HTTP 통합 테스트
    └── Support/                       # 인메모리 SQLite, FixedTimeProvider, 테스트 데이터 헬퍼
```

---

## 4. ERD 요약

```mermaid
erDiagram
    Users ||--o{ Orders : "주문한다"
    Orders ||--|{ OrderItems : "포함한다"
    Products ||--o{ OrderItems : "참조된다"

    Users {
        int Id PK
        string Email UK "소문자 정규화"
        string PasswordHash "PBKDF2 해시"
        string Name
        string Role "Customer | Admin"
        long CreatedAt
    }

    Products {
        int Id PK
        string Sku UK "대문자 정규화"
        string Name
        string Description
        string Category
        long Price "원 단위 정수"
        int Stock "현재 재고"
        bool IsActive "소프트 삭제"
        int Version "낙관적 동시성 토큰"
        long CreatedAt
        long UpdatedAt
    }

    Orders {
        int Id PK
        string OrderNumber UK "ORD-yyyyMMdd-XXXXXXXX"
        int UserId FK
        string Status "Pending|Paid|Shipped|Completed|Cancelled"
        long TotalAmount "원 단위 정수"
        string CancelReason
        int Version "낙관적 동시성 토큰"
        long CreatedAt
        long PaidAt
        long ShippedAt
        long CompletedAt
        long CancelledAt
    }

    OrderItems {
        int Id PK
        int OrderId FK
        int ProductId FK
        string ProductName "주문 시점 스냅샷"
        string ProductSku "주문 시점 스냅샷"
        long UnitPrice "주문 시점 스냅샷"
        int Quantity
    }
```

### 테이블 설계 포인트

- **`OrderItems`의 스냅샷 컬럼(`ProductName`, `ProductSku`, `UnitPrice`)**: 주문 이후 상품명/가격이 바뀌어도 과거 주문 내역은 주문 당시 기준으로 보존됩니다.
- **금액은 원(KRW) 단위 정수(`long`)**: 부동소수점 오차를 원천 차단하고 SQLite의 정렬·비교·인덱스가 그대로 동작합니다.
- **`DateTimeOffset` → UTC Unix 밀리초(`INTEGER`) 변환 저장**: SQLite가 `DateTimeOffset` 정렬을 지원하지 않아 값 변환기(ValueConverter)로 정수 저장 → `ORDER BY CreatedAt`과 인덱스가 정상 동작합니다.
- **소프트 삭제(`Products.IsActive`)**: 판매 중지 상품은 고객 목록/단건 조회에서 404로 숨기고, 기존 주문 내역과 통계는 보존합니다.
- **`Order.Cascade` / `Product.Restrict`**: 주문 항목은 주문 삭제 시 함께 삭제되지만, 주문 이력이 있는 상품은 물리 삭제가 불가능하도록 제약(`Restrict`)을 걸었습니다.

---

## 5. 핵심 설계 포인트 / 트러블슈팅

### 5-1. 동시성 제어 — "마지막 재고 1개, 동시 주문 12건"에서 초과 판매를 막아라 ⭐

**문제**: 여러 요청이 동시에 같은 상품의 재고를 읽고 "재고 있음"을 확인한 뒤 각자 차감하면, 두 번째 요청은 이미 0이 된 재고를 다시 차감하여 재고가 음수가 되는 **초과 판매(Lost Update)** 가 발생합니다.

**해결 — 낙관적 동시성 제어(Optimistic Concurrency)**

1. `Product`와 `Order`에 `[ConcurrencyCheck] public int Version` 토큰을 둡니다.
2. `AppDbContext.SaveChangesAsync()` 오버라이드에서 수정된 `Product`/`Order`의 `Version`을 "원래 값 + 1"로 자동 증가시킵니다.
3. EF Core가 생성하는 UPDATE 문에는 동시성 토큰 조건이 자동으로 붙습니다.

```sql
UPDATE "Products" SET "Stock" = @newStock, "UpdatedAt" = @now, "Version" = @next
WHERE "Id" = @id AND "Version" = @originalVersion;
-- 영향받은 행이 0이면 DbUpdateConcurrencyException 발생 → 해당 트랜잭션 롤백
```

4. `OrderService.CreateOrderAsync()`는 충돌 시 `ChangeTracker.Clear()` 후 **최신 재고를 다시 읽어 최대 5회 재시도**합니다.
   - 재시도 시점에 재고가 부족하면 즉시 `409 INSUFFICIENT_STOCK`
   - 재시도가 모두 소진되면 `409 CONCURRENCY_CONFLICT`
5. 주문(`Orders`) + 주문 항목(`OrderItems`) + 재고 차감은 **한 번의 `SaveChangesAsync()`** 로 저장되어 EF Core가 자동으로 하나의 트랜잭션으로 묶습니다(모두 성공 또는 모두 롤백).
6. 동시 주문이 몰릴 때 상품 ID 순으로 처리하고, SQLite는 WAL 모드 + `SQLITE_BUSY` 재시도(`ConcurrencyRetry.IsTransientLock`)로 일시적 잠금을 흡수합니다.

**검증 (테스트로 증명)**

| 테스트 | 시나리오 | 기대 결과 |
| --- | --- | --- |
| `OrderConcurrencyTests.ConcurrentOrders_ShouldNeverOversell…` | 재고 5개 상품에 12개 DbContext가 동시에 1개씩 주문 | 성공 5건 / 충돌 7건, 최종 재고 0, `Version` 5 |
| `OrderConcurrencyTests.ConcurrentCancelAndRestock…` | 같은 주문에 동시 취소 5건 + 재고 입고 3건 | 취소 정확히 1건만 성공(재고 이중 복구 0), 최종 재고 = 10 + 입고 성공 수 |
| `ApiIntegrationTests.ConcurrentHttpOrders_ShouldNeverOversell` | HTTP POST `/api/orders` 12건 동시 호출 | 201 정확히 5건, 409 정확히 7건, 재고 0, 생성 주문 5건 |

> **왜 비관적 락(`SELECT ... FOR UPDATE`) 대신 낙관적 동시성인가?**
> SQLite는 행 단위 락을 제공하지 않고, 실무 RDBMS에서도 재고처럼 "충돌이 드물지만 충돌 시 재시도로 해결 가능한" 도메인에는 낙관적 동시성이 락 대기·교착 위험 없이 잘 맞습니다. 충돌 감지를 DB의 조건부 UPDATE로 원자적으로 수행하므로 애플리케이션 레벨의 경쟁 조건도 안전하게 막습니다.

### 5-2. 주문 상태 머신(State Machine)과 재고 복구

```
Pending ──▶ Paid ──▶ Shipped ──▶ Completed
   │          │
   └──────────┴──▶ Cancelled  (재고 자동 복구)
```

| 현재 상태 | 허용되는 다음 상태 | 비고 |
| --- | --- | --- |
| `Pending` | `Paid`, `Cancelled` | 고객 취소 가능 |
| `Paid` | `Shipped`, `Cancelled` | 고객 취소 가능 |
| `Shipped` | `Completed` | **취소 불가** (`409 INVALID_ORDER_STATE`) |
| `Completed` | 없음 | 종료 상태 |
| `Cancelled` | 없음 | 재고 복구 완료, 재취소 불가(`409 ORDER_ALREADY_CANCELLED`) |

- 전이 규칙은 `OrderStatusTransitions`에 단일 정의되어 서비스와 테스트가 같은 규칙을 공유합니다.
- 취소(`고객 POST /api/orders/{id}/cancel`, `관리자 PATCH /api/orders/{id}/status` → `Cancelled`) 시 주문 항목 수량만큼 상품 재고를 복구합니다.
- 이미 같은 상태로의 변경 요청은 **멱등(no-op)** 으로 현재 주문을 반환합니다.
- 상태마다 타임스탬프(`PaidAt`, `ShippedAt`, `CompletedAt`, `CancelledAt`)를 기록합니다.

### 5-3. 전역 예외 처리 — 모든 오류를 `ProblemDetails`로 통일

- `IExceptionHandler` 기반 `GlobalExceptionHandler`가 비즈니스 예외(`AppException` 파생)와 미처리 예외를 모두 **RFC 7807 ProblemDetails** 로 변환합니다.
- 응답 본문에 클라이언트 분기용 `code`(예: `INSUFFICIENT_STOCK`)와 추적용 `traceId`를 포함합니다.
- 모델 유효성 검증 실패(400), JWT 인증 실패(401), 권한 부족(403)도 동일한 JSON 형태로 통일했습니다.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "요청을 처리할 수 없는 상태입니다.",
  "status": 409,
  "detail": "'27인치 QHD 모니터' 상품의 재고가 부족합니다. (요청 2개, 남은 재고 1개)",
  "instance": "/api/orders",
  "code": "INSUFFICIENT_STOCK",
  "traceId": "0HNQR842R1NHJ:00000001"
}
```

### 5-4. 인증·인가와 보안

- **비밀번호**: PBKDF2-HMAC-SHA256, 랜덤 솔트(16B), 100,000회 반복, `FixedTimeEquals` 비교. 평문/복호화 가능한 형태로 저장하지 않습니다.
- **JWT**: HMAC-SHA256 서명, Issuer/Audience/만료(기본 60분) 검증. `NameIdentifier`, `Name`, `Email`, `Role` 클레임 포함. `Admin`은 `[Authorize(Roles = "Admin")]`, 주문 생성은 `[Authorize(Roles = "Customer")]`로 분리.
- **리소스 소유권 검증**: 고객은 본인 주문만 조회/취소할 수 있으며 타인 주문 접근 시 `403 ORDER_ACCESS_DENIED`.
- **계정 탐색 방지**: 로그인 실패 시 이메일 미존재/비밀번호 불일치를 동일한 메시지(`INVALID_CREDENTIALS`)로 응답합니다.
- **운영 배포 시 주의**: `appsettings.json`의 `Jwt:Key`는 개발용 예시 값입니다. 실서비스에서는 환경 변수/시크릿 저장소로 주입하고 32자 이상의 임의 키를 사용해야 합니다.

### 5-5. 개발 중 실제로 해결한 트러블슈팅

| 문제 | 원인 | 해결 |
| --- | --- | --- |
| 상품 목록 정렬 시 `NotSupportedException: SQLite does not support expressions of type 'DateTimeOffset' in ORDER BY clauses` | SQLite 프로바이더가 `DateTimeOffset` 정렬을 지원하지 않음 | 모든 `DateTimeOffset` 속성에 `ValueConverter<DateTimeOffset, long>`(UTC Unix ms) 적용 → 정렬·인덱스 정상 동작 |
| 동시 취소 요청 시 재고 이중 복구 가능성 | 주문 상태 변경에 동시성 검사가 없으면 두 요청이 모두 취소 성공 가능 | `Order.Version`도 동시성 토큰으로 지정하여 같은 주문에 대한 동시 상태 변경을 한 건만 성공시킴 |
| 동시 주문 시 `SQLITE_BUSY` 일시 오류 | SQLite 동시 쓰기 잠금 | WAL 모드 활성화 + `Default Timeout=30` + 잠금 오류(`SqliteErrorCode 5/6`) 재시도 |

---

## 6. API 엔드포인트 명세

> 기본 주소: `http://localhost:5080` · 모든 응답은 JSON(오류는 `application/problem+json`) · Enum 값은 문자열(`"Pending"`, `"Customer"` 등)로 주고받습니다.

### Auth — 인증

| Method | Endpoint | 권한 | 설명 | 주요 응답 |
| --- | --- | --- | --- | --- |
| POST | `/api/auth/register` | 공개 | 회원가입(기본 역할 `Customer`) + JWT 발급 | `201` AuthResponse, `400` WEAK_PASSWORD, `409` EMAIL_ALREADY_EXISTS |
| POST | `/api/auth/login` | 공개 | 로그인 + JWT 발급 | `200` AuthResponse, `401` INVALID_CREDENTIALS |
| GET | `/api/auth/me` | 인증 | 내 정보 조회 | `200` UserResponse |

### Products — 상품·재고

| Method | Endpoint | 권한 | 설명 | 주요 응답 |
| --- | --- | --- | --- | --- |
| GET | `/api/products` | 공개 | 상품 검색·필터·정렬·페이지네이션 목록 | `200` PagedResult\<ProductResponse\> |
| GET | `/api/products/{id}` | 공개 | 상품 단건 조회(비활성 상품은 관리자만) | `200` ProductResponse, `404` PRODUCT_NOT_FOUND |
| POST | `/api/products` | `Admin` | 상품 등록 | `201` ProductResponse, `409` SKU_ALREADY_EXISTS |
| PUT | `/api/products/{id}` | `Admin` | 상품 정보 수정(재고 제외) | `200` ProductResponse, `404`, `409` |
| POST | `/api/products/{id}/stock` | `Admin` | 재고 입고(현재 재고 + quantity) | `200` ProductResponse, `404`, `409` CONCURRENCY_CONFLICT |
| DELETE | `/api/products/{id}` | `Admin` | 판매 중지(소프트 삭제) | `204` No Content, `404` |

**GET `/api/products` 쿼리 파라미터**

| 이름 | 타입 | 설명 |
| --- | --- | --- |
| `search` | string | 상품명·SKU·설명 부분 검색 |
| `category` | string | 카테고리 필터(대소문자 무시) |
| `minPrice` / `maxPrice` | number | 가격 범위(원) |
| `inStockOnly` | bool | 품절 상품 제외 |
| `sort` | string | `newest`(기본), `name`, `price_asc`, `price_desc`, `stock` |
| `page` / `pageSize` | int | 페이지(기본 1) / 크기(1~100, 기본 10) |
| `includeInactive` | bool | 판매 중지 상품 포함(관리자 토큰일 때만 적용) |

### Orders — 주문

| Method | Endpoint | 권한 | 설명 | 주요 응답 |
| --- | --- | --- | --- | --- |
| POST | `/api/orders` | `Customer` | 주문 생성(재고 즉시 차감) | `201` OrderResponse, `404` PRODUCT_NOT_FOUND, `409` INSUFFICIENT_STOCK / PRODUCT_INACTIVE / CONCURRENCY_CONFLICT |
| GET | `/api/orders/my` | 인증 | 내 주문 목록(최신순, 페이지네이션) | `200` PagedResult\<OrderResponse\> |
| GET | `/api/orders` | `Admin` | 전체 주문 목록(`status` 필터) | `200` PagedResult\<OrderResponse\> |
| GET | `/api/orders/{id}` | 인증(본인/Admin) | 주문 단건 조회 | `200` OrderResponse, `403` ORDER_ACCESS_DENIED, `404` ORDER_NOT_FOUND |
| POST | `/api/orders/{id}/cancel` | 인증(본인/Admin) | 주문 취소 + 재고 복구(본문 선택: `{ "reason": "..." }`) | `200` OrderResponse, `403`, `404`, `409` INVALID_ORDER_STATE / ORDER_ALREADY_CANCELLED |
| PATCH | `/api/orders/{id}/status` | `Admin` | 주문 상태 변경(`{ "status": "Paid", "cancelReason": null }`) | `200` OrderResponse, `400` INVALID_TARGET_STATUS, `409` INVALID_ORDER_STATE |

### 기타

| Method | Endpoint | 권한 | 설명 |
| --- | --- | --- | --- |
| GET | `/health` | 공개 | 헬스 체크(`{ "status": "ok" }`) |
| GET | `/swagger` | 공개 | Swagger UI (OpenAPI 문서: `/swagger/v1/swagger.json`) |

### 공통 오류 코드

| HTTP | `code` | 의미 |
| --- | --- | --- |
| 400 | `VALIDATION_FAILED` | 요청 본문/파라미터 유효성 검증 실패 |
| 400 | `WEAK_PASSWORD` / `INVALID_TARGET_STATUS` / `EMPTY_ORDER` / `INVALID_QUANTITY` / `STOCK_OVERFLOW` | 도메인 입력 규칙 위반 |
| 401 | `UNAUTHORIZED` / `INVALID_CREDENTIALS` | 토큰 없음·만료 또는 로그인 실패 |
| 403 | `FORBIDDEN` / `ORDER_ACCESS_DENIED` | 역할 부족 또는 타인 주문 접근 |
| 404 | `PRODUCT_NOT_FOUND` / `ORDER_NOT_FOUND` / `USER_NOT_FOUND` | 리소스 없음 |
| 409 | `INSUFFICIENT_STOCK` | 재고 부족(초과 주문 차단) |
| 409 | `PRODUCT_INACTIVE` | 판매 중지 상품 주문 시도 |
| 409 | `SKU_ALREADY_EXISTS` / `EMAIL_ALREADY_EXISTS` | 중복 데이터 |
| 409 | `INVALID_ORDER_STATE` | 허용되지 않는 주문 상태 전이(예: 배송 후 취소) |
| 409 | `ORDER_ALREADY_CANCELLED` | 이미 취소된 주문 재취소 |
| 409 | `CONCURRENCY_CONFLICT` | 동시성 충돌(재시도 소진) — 잠시 후 재요청 |
| 500 | `INTERNAL_SERVER_ERROR` | 처리되지 않은 서버 오류 |

---

## 7. 로컬 실행 및 테스트 방법

### 요구 사항

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) 이상 (개발·검증 환경: 8.0.428 / Linux x64)
- 별도 DB·도커·외부 계정 불필요

### 실행

```bash
cd order-inventory-api

# (선택) 패키지 복원
dotnet restore

# 빌드
dotnet build

# 실행 (http://localhost:5080)
dotnet run --project src/OrderInventoryApi
```

- Swagger UI: <http://localhost:5080/swagger>
- 헬스 체크: <http://localhost:5080/health>
- 최초 기동 시 `src/OrderInventoryApi/orderinventory.db` 파일이 자동 생성되고 시드 데이터가 들어갑니다. (DB를 초기화하려면 실행을 멈추고 `orderinventory.db*` 파일 삭제)

### 시드 계정 및 데이터

| 역할 | 이메일 | 비밀번호 |
| --- | --- | --- |
| `Admin` | `admin@orderinventory.local` | `Admin1234!` |
| `Customer` | `customer@orderinventory.local` | `Customer1234!` |

- 상품 10종(전자기기·생활용품·가구·문구·가방 카테고리, 품절 상품 1종 포함)
- 고객 계정의 `Pending` 주문 1건(`ORD-SEED-0001`)

### Swagger UI에서 빠르게 시험하기

1. `POST /api/auth/login` 에 `{ "email": "customer@orderinventory.local", "password": "Customer1234!" }` 실행 → 응답의 `accessToken` 복사
2. 우측 상단 **Authorize** 버튼 클릭 → `accessToken` 값만 입력 (Swagger가 `Bearer ` 접두사를 자동으로 붙임)
3. `POST /api/orders` 로 주문 생성 → `GET /api/products/{id}` 로 재고 감소 확인 → `POST /api/orders/{id}/cancel` 로 재고 복구 확인
4. 관리자 기능은 `admin@orderinventory.local` 로 다시 로그인 후 토큰을 교체해 테스트

### curl 예시

```bash
# 1) 고객 로그인 → 토큰 추출
TOKEN=$(curl -s -X POST http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"customer@orderinventory.local","password":"Customer1234!"}' \
  | python3 -c "import sys,json; print(json.load(sys.stdin)['accessToken'])")

# 2) 주문 생성 (상품 ID 3번 1개)
curl -s -X POST http://localhost:5080/api/orders \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"items":[{"productId":3,"quantity":1}]}'

# 3) 내 주문 목록
curl -s http://localhost:5080/api/orders/my -H "Authorization: Bearer $TOKEN"
```

### 테스트 실행

```bash
dotnet test
```

**검증 결과 (2026-12-16, .NET SDK 8.0.428 / Linux x64)**

- `dotnet build` — **성공, 코드 경고 0 / 오류 0**
- `dotnet test` — **35개 테스트 전체 통과** (연속 3회 실행 모두 통과)

| 구분 | 파일 | 테스트 수(케이스) | 검증 내용 |
| --- | --- | --- | --- |
| 상품 서비스 | `Services/ProductServiceTests.cs` | 7 | 등록/SKU 정규화·중복 409, 검색·카테고리·가격 필터·정렬·페이지네이션, 수정·버전 증가, 재고 입고, 소프트 삭제 노출 규칙, 404 |
| 주문 서비스 | `Services/OrderServiceTests.cs` | 14 | 재고 차감·총액 계산·스냅샷, 중복 상품 줄 합산, 재고 부족 409(변경 없음), 판매 중지 상품, 없는 상품 404, 취소 재고 복구(Pending/Paid), 배송 후 취소 불가, 타인 주문 403, 중복 취소 방지, 상태 머신 전이·타임스탬프, 멱등 처리, 관리자 취소 재고 복구 |
| 인증 서비스 | `Services/AuthServiceTests.cs` | 7 | PBKDF2 해시 저장·검증, Customer 역할·JWT 클레임, 대소문자 무시 중복 이메일 409, 약한 비밀번호 400(3케이스), 로그인 성공/실패 401 |
| 동시성(서비스) | `Services/OrderConcurrencyTests.cs` | 2 | 파일 DB + 다중 DbContext로 12개 동시 주문 → 정확히 재고만큼 성공, 초과 판매 0건 / 동시 취소·입고 시 일관성 |
| HTTP 통합 | `Integration/ApiIntegrationTests.cs` | 5 | 시드·공개 조회, 401/403 ProblemDetails, 주문 생성→결제→취소 전체 흐름, 배송 후 취소 불가 및 상태 전이, 검증/도메인 오류 코드, **동시 HTTP 주문 12건 → 201 5건 / 409 7건** |

> 테스트는 인메모리 SQLite(서비스 단위)와 임시 파일 SQLite(동시성·통합)를 사용해 실제 프로바이더의 제약·동시성 동작을 그대로 검증합니다.

---

## 8. 포트폴리오 어필 포인트 (면접 대비 요약)

1. **동시성 제어를 코드와 테스트로 증명**: "재고 5개에 동시 주문 12건 → 5건 성공·7건 409·최종 재고 0"을 통합 테스트로 자동 검증합니다. 낙관적 동시성 토큰(`Version`)이 EF Core UPDATE의 `WHERE` 절에 어떻게 반영되는지, 충돌 시 왜 `ChangeTracker.Clear()` 후 재시도해야 하는지 설명할 수 있습니다.
2. **도메인 규칙의 한곳 집중**: 주문 상태 전이 규칙을 `OrderStatusTransitions`로 분리하고, 상태 전이·재고 복구·멱등 처리를 서비스 계층에서 일관되게 처리했습니다.
3. **일관된 API 계약**: 모든 실패 응답이 `ProblemDetails` + `code` + `traceId`로 통일되어 프론트엔드가 오류 코드로 분기할 수 있습니다.
4. **실무형 검색 API**: 검색·카테고리·가격 범위·정렬·페이지네이션을 모두 서버 쿼리(SQL)로 처리하고, 목록 응답은 DTO 프로젝션으로 N+1을 방지했습니다.
5. **보안 기본기**: PBKDF2 비밀번호 해시, JWT 역할 기반 인가, 소유권 검증, 계정 탐색 방지 메시지, 운영 키 분리 주의점 문서화.
6. **재현 가능성**: 외부 DB 없이 `dotnet run` / `dotnet test`만으로 전체 기능과 동시성 시나리오를 검증 가능.

### 향후 개선 아이디어

- Refresh Token + 로테이션, 로그아웃(토큰 블랙리스트)
- 결제 도메인 분리(모의 결제 PG 연동) 및 주문 만료(`Pending` → 자동 취소) 배치
- 재고 이력 테이블(입고/차감/복구 감사 로그)
- 분산 환경 대비 분산 락(Redis) 또는 메시지 큐 기반 주문 처리 비교 문서
- Docker Compose, GitHub Actions CI(`dotnet test`), EF Core 마이그레이션 도입

---

## 9. 라이선스 / 비고

개인 포트폴리오 목적의 학습·시연 프로젝트입니다. `appsettings.json`의 JWT 키와 시드 계정 비밀번호는 로컬 데모용이며 운영 환경에 그대로 사용하면 안 됩니다.

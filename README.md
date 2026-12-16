# OrderInventoryApi

ASP.NET Core 8, EF Core(SQLite), JWT, Swagger로 만든 주문·재고 관리 REST API다.

주문·재고 도메인에서 생기는 동시성 문제, 주문 상태 전이, 권한 분리, 오류 응답 형식을 직접 구현하고 테스트로 검증했다. 별도 DB 서버 없이 `dotnet run`으로 실행된다.

## 기능

- 상품 등록·수정·검색·소프트 삭제, 재고 입고
- 주문 생성, 내 주문 조회, 취소, 관리자 상태 변경
- 회원가입·로그인, JWT 인증과 `Admin`/`Customer` 역할 분리
- `Product.Version`, `Order.Version` 낙관적 동시성 제어로 초과 판매를 막는다
- 주문 상태 전이: `Pending → Paid → Shipped → Completed`, `Pending`/`Paid`에서 `Cancelled` 가능(취소 시 재고 복구)
- 모든 오류 응답을 RFC 7807 ProblemDetails + `code` + `traceId`로 통일
- xUnit 테스트 35개(서비스 단위, HTTP 통합, 동시 주문 12건 → 5건 성공 / 7건 409)

## 사용 기술

- ASP.NET Core 8 Web API, EF Core 8 + SQLite
- JWT Bearer 인증(HMAC-SHA256, 역할 클레임), PBKDF2-HMAC-SHA256 비밀번호 해시, Swashbuckle 6.9.0(Swagger UI), xUnit + `WebApplicationFactory`

## 프로젝트 구조

```
src/OrderInventoryApi/
├─ Controllers/     Auth, Products, Orders
├─ Services/        AuthService, ProductService, OrderService
├─ Data/            AppDbContext, DbInitializer
├─ Domain/          Entities, Enums(OrderStatusTransitions)
├─ Dtos/            요청·응답 DTO
├─ Security/        JwtTokenService, Pbkdf2PasswordHasher
├─ Infrastructure/  GlobalExceptionHandler
└─ Common/          예외, ConcurrencyRetry, PagedResult

tests/OrderInventoryApi.Tests/
├─ Services/        서비스 단위·동시성 테스트
├─ Integration/     HTTP 통합 테스트
└─ Support/         인메모리·임시 파일 SQLite, 고정 TimeProvider
```

## 동시성 제어

`Product`와 `Order`에 `[ConcurrencyCheck]` `Version` 토큰을 둔다. `AppDbContext.SaveChangesAsync()`에서 수정된 엔티티의 `Version`을 1 올리고, EF Core가 UPDATE의 `WHERE` 절에 원래 `Version`을 자동으로 붙인다. 영향받은 행이 0이면 `DbUpdateConcurrencyException`이 나고 트랜잭션을 롤백한다.

`OrderService.CreateOrderAsync()`는 충돌 시 `ChangeTracker.Clear()` 후 최신 재고를 다시 읽어 최대 5회 재시도한다. 재고가 부족하면 `409 INSUFFICIENT_STOCK`, 재시도가 모두 소진되면 `409 CONCURRENCY_CONFLICT`를 돌려준다. 주문, 주문 항목, 재고 차감은 한 번의 `SaveChangesAsync()`로 저장되어 하나의 트랜잭션으로 묶인다.

동시 주문 테스트는 재고 5개 상품에 12건을 동시에 요청해 5건 성공, 7건 409, 최종 재고 0을 확인한다.

## 주문 상태

| 현재 상태 | 다음 상태 | 비고 |
| --- | --- | --- |
| `Pending` | `Paid`, `Cancelled` | 고객 취소 가능 |
| `Paid` | `Shipped`, `Cancelled` | 고객 취소 가능 |
| `Shipped` | `Completed` | 취소 불가(`409 INVALID_ORDER_STATE`) |
| `Completed` | 없음 | 종료 상태 |
| `Cancelled` | 없음 | 재고 복구 완료, 재취소 불가 |

전이 규칙은 `OrderStatusTransitions` 한 곳에 정의하고 서비스와 테스트가 같은 규칙을 쓴다. 이미 같은 상태로 바꾸는 요청은 현재 주문을 그대로 돌려주는 멱등 처리다.

## 실행

.NET 8 SDK만 있으면 된다.

```bash
git clone https://github.com/hayul2/order-inventory-api.git
cd order-inventory-api
dotnet run --project src/OrderInventoryApi
```

- http://localhost:5080 — API
- http://localhost:5080/swagger — Swagger UI
- http://localhost:5080/health — 헬스 체크
- 첫 실행 때 `src/OrderInventoryApi/orderinventory.db`가 자동으로 만들어지고 시드 데이터가 들어간다.

### 시드 계정

| 역할 | 이메일 | 비밀번호 |
| --- | --- | --- |
| `Admin` | `admin@orderinventory.local` | `Admin1234!` |
| `Customer` | `customer@orderinventory.local` | `Customer1234!` |

상품 10종과 고객 계정의 `Pending` 주문 1건(`ORD-SEED-0001`)이 시드로 들어간다. `appsettings.json`의 JWT 키와 시드 비밀번호는 로컬 데모용이다.

### 테스트

```bash
dotnet test
```

xUnit 테스트 35개가 통과한다. 서비스 단위 테스트는 인메모리 SQLite, 동시성·통합 테스트는 임시 파일 SQLite를 쓴다.

## 주요 API

| Method | Path | 권한 | 설명 |
| --- | --- | --- | --- |
| POST | `/api/auth/register` | 공개 | 회원가입 + JWT 발급 |
| POST | `/api/auth/login` | 공개 | 로그인 + JWT 발급 |
| GET | `/api/products` | 공개 | 상품 검색·필터·정렬·페이지네이션 |
| GET | `/api/products/{id}` | 공개 | 상품 단건 조회 |
| POST | `/api/products` | `Admin` | 상품 등록 |
| PUT | `/api/products/{id}` | `Admin` | 상품 수정(재고 제외) |
| POST | `/api/products/{id}/stock` | `Admin` | 재고 입고 |
| DELETE | `/api/products/{id}` | `Admin` | 판매 중지(소프트 삭제) |
| POST | `/api/orders` | `Customer` | 주문 생성(재고 즉시 차감) |
| GET | `/api/orders/my` | 인증 | 내 주문 목록 |
| GET | `/api/orders` | `Admin` | 전체 주문 목록 |
| GET | `/api/orders/{id}` | 본인/`Admin` | 주문 단건 조회 |
| POST | `/api/orders/{id}/cancel` | 본인/`Admin` | 주문 취소 + 재고 복구 |
| PATCH | `/api/orders/{id}/status` | `Admin` | 주문 상태 변경 |

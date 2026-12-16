using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OrderInventoryApi.Common;
using OrderInventoryApi.Domain.Enums;
using OrderInventoryApi.Dtos.Auth;
using OrderInventoryApi.Dtos.Orders;
using OrderInventoryApi.Dtos.Products;
using Xunit;

namespace OrderInventoryApi.Tests.Integration;

public class ApiIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string AdminEmail = "admin@orderinventory.local";
    private const string AdminPassword = "Admin1234!";
    private const string CustomerEmail = "customer@orderinventory.local";
    private const string CustomerPassword = "Customer1234!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly CustomWebApplicationFactory _factory;

    public ApiIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    // ------------------------------------------------------------------ 헬퍼

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string email, string password)
    {
        var client = _factory.CreateClient();
        var response = await PostJsonAsync(client, "/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(auth);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    private static Task<HttpResponseMessage> PostJsonAsync<T>(HttpClient client, string url, T body)
        => client.PostAsync(url, new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json"));

    private static Task<HttpResponseMessage> PutJsonAsync<T>(HttpClient client, string url, T body)
        => client.PutAsync(url, new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json"));

    private static Task<HttpResponseMessage> PatchJsonAsync<T>(HttpClient client, string url, T body)
        => client.PatchAsync(url, new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json"));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var result = await response.Content.ReadFromJsonAsync<T>(JsonOptions);
        Assert.NotNull(result);
        return result!;
    }

    private static async Task<string?> ReadProblemCodeAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private static async Task<ProductResponse> CreateProductAsync(HttpClient adminClient, string sku, int stock, long price = 10_000)
    {
        var response = await PostJsonAsync(adminClient, "/api/products", new CreateProductRequest
        {
            Sku = sku,
            Name = $"통합테스트 상품 {sku}",
            Description = "통합 테스트용 상품",
            Category = "테스트",
            Price = price,
            Stock = stock
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<ProductResponse>(response);
    }

    private static async Task<OrderResponse> CreateOrderAsync(HttpClient customerClient, int productId, int quantity)
    {
        var response = await PostJsonAsync(customerClient, "/api/orders", new CreateOrderRequest
        {
            Items = new List<OrderItemRequest> { new() { ProductId = productId, Quantity = quantity } }
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<OrderResponse>(response);
    }

    // ------------------------------------------------------------------ 테스트

    [Fact]
    public async Task SeededCatalog_ShouldBePublic_AndProtectedEndpoints_ShouldReturnProperProblemDetails()
    {
        var anonymous = _factory.CreateClient();

        var productsResponse = await anonymous.GetAsync("/api/products?pageSize=50");
        Assert.Equal(HttpStatusCode.OK, productsResponse.StatusCode);
        var products = await ReadAsync<PagedResult<ProductResponse>>(productsResponse);
        Assert.True(products.TotalCount >= 10);
        Assert.Contains(products.Items, p => p.Sku == "SKU-MECH-001");

        // 인증 없이 관리자 API 호출 → 401 ProblemDetails
        var unauthorized = await anonymous.GetAsync("/api/orders");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal("UNAUTHORIZED", await ReadProblemCodeAsync(unauthorized));

        // Customer 토큰으로 관리자 API 호출 → 403 ProblemDetails
        var customer = await CreateAuthenticatedClientAsync(CustomerEmail, CustomerPassword);
        var forbidden = await customer.GetAsync("/api/orders");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal("FORBIDDEN", await ReadProblemCodeAsync(forbidden));

        // 내 정보 조회
        var meResponse = await customer.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var me = await ReadAsync<UserResponse>(meResponse);
        Assert.Equal(CustomerEmail, me.Email);
        Assert.Equal(UserRole.Customer, me.Role);
    }

    [Fact]
    public async Task FullOrderLifecycle_ShouldDeductAndRestoreStock_AndEnforceOwnershipAndRoles()
    {
        var admin = await CreateAuthenticatedClientAsync(AdminEmail, AdminPassword);
        var customer = await CreateAuthenticatedClientAsync(CustomerEmail, CustomerPassword);

        var product = await CreateProductAsync(admin, "SKU-IT-LIFE-001", stock: 5, price: 12_000);

        // 주문 생성 → 201 + 재고 차감 + Pending
        var order = await CreateOrderAsync(customer, product.Id, 2);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(24_000, order.TotalAmount);
        Assert.StartsWith("ORD-", order.OrderNumber);

        var afterOrder = await ReadAsync<ProductResponse>(await customer.GetAsync($"/api/products/{product.Id}"));
        Assert.Equal(3, afterOrder.Stock);
        Assert.Equal(1, afterOrder.Version);

        // 고객은 주문 상태 변경 API(관리자 전용)를 호출할 수 없다 → 403
        var customerPatch = await PatchJsonAsync(customer, $"/api/orders/{order.Id}/status", new UpdateOrderStatusRequest { Status = OrderStatus.Paid });
        Assert.Equal(HttpStatusCode.Forbidden, customerPatch.StatusCode);

        // 내 주문 조회
        var myOrders = await ReadAsync<PagedResult<OrderResponse>>(await customer.GetAsync("/api/orders/my"));
        Assert.Contains(myOrders.Items, o => o.Id == order.Id);

        // 관리자: 결제 완료 처리
        var paidResponse = await PatchJsonAsync(admin, $"/api/orders/{order.Id}/status", new UpdateOrderStatusRequest { Status = OrderStatus.Paid });
        Assert.Equal(HttpStatusCode.OK, paidResponse.StatusCode);
        var paid = await ReadAsync<OrderResponse>(paidResponse);
        Assert.Equal(OrderStatus.Paid, paid.Status);
        Assert.NotNull(paid.PaidAt);

        // 고객: Paid 상태에서 취소 가능 → 재고 복구
        var cancelResponse = await PostJsonAsync(customer, $"/api/orders/{order.Id}/cancel", new CancelOrderRequest { Reason = "단순 변심" });
        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);
        var cancelled = await ReadAsync<OrderResponse>(cancelResponse);
        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        Assert.Equal("단순 변심", cancelled.CancelReason);
        Assert.NotNull(cancelled.CancelledAt);

        var afterCancel = await ReadAsync<ProductResponse>(await admin.GetAsync($"/api/products/{product.Id}"));
        Assert.Equal(5, afterCancel.Stock);

        // 중복 취소 → 409 ORDER_ALREADY_CANCELLED (재고 이중 복구 없음)
        var secondCancel = await PostJsonAsync(customer, $"/api/orders/{order.Id}/cancel", new CancelOrderRequest());
        Assert.Equal(HttpStatusCode.Conflict, secondCancel.StatusCode);
        Assert.Equal("ORDER_ALREADY_CANCELLED", await ReadProblemCodeAsync(secondCancel));

        var afterSecondCancel = await ReadAsync<ProductResponse>(await admin.GetAsync($"/api/products/{product.Id}"));
        Assert.Equal(5, afterSecondCancel.Stock);
    }

    [Fact]
    public async Task ShippedOrder_CannotBeCancelled_AndOnlyValidTransitionsAreAllowed()
    {
        var admin = await CreateAuthenticatedClientAsync(AdminEmail, AdminPassword);
        var customer = await CreateAuthenticatedClientAsync(CustomerEmail, CustomerPassword);

        var product = await CreateProductAsync(admin, "SKU-IT-SHIP-001", stock: 3);

        // Pending → Shipped 건너뛰기 → 409
        var order = await CreateOrderAsync(customer, product.Id, 1);
        var skipResponse = await PatchJsonAsync(admin, $"/api/orders/{order.Id}/status", new UpdateOrderStatusRequest { Status = OrderStatus.Shipped });
        Assert.Equal(HttpStatusCode.Conflict, skipResponse.StatusCode);
        Assert.Equal("INVALID_ORDER_STATE", await ReadProblemCodeAsync(skipResponse));

        // 정상 전이: Paid → Shipped
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync(admin, $"/api/orders/{order.Id}/status", new UpdateOrderStatusRequest { Status = OrderStatus.Paid })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PatchJsonAsync(admin, $"/api/orders/{order.Id}/status", new UpdateOrderStatusRequest { Status = OrderStatus.Shipped })).StatusCode);

        // 배송 시작 후 고객 취소 → 409
        var cancelResponse = await PostJsonAsync(customer, $"/api/orders/{order.Id}/cancel", new CancelOrderRequest { Reason = "늦은 취소" });
        Assert.Equal(HttpStatusCode.Conflict, cancelResponse.StatusCode);
        Assert.Equal("INVALID_ORDER_STATE", await ReadProblemCodeAsync(cancelResponse));

        // Shipped → Completed
        var completedResponse = await PatchJsonAsync(admin, $"/api/orders/{order.Id}/status", new UpdateOrderStatusRequest { Status = OrderStatus.Completed });
        Assert.Equal(HttpStatusCode.OK, completedResponse.StatusCode);
        var completed = await ReadAsync<OrderResponse>(completedResponse);
        Assert.Equal(OrderStatus.Completed, completed.Status);
        Assert.NotNull(completed.CompletedAt);

        // 완료된 주문은 관리자도 취소 불가
        var adminCancel = await PatchJsonAsync(admin, $"/api/orders/{order.Id}/status", new UpdateOrderStatusRequest { Status = OrderStatus.Cancelled });
        Assert.Equal(HttpStatusCode.Conflict, adminCancel.StatusCode);
        Assert.Equal("INVALID_ORDER_STATE", await ReadProblemCodeAsync(adminCancel));

        // 재고는 그대로 차감된 상태
        var productAfter = await ReadAsync<ProductResponse>(await admin.GetAsync($"/api/products/{product.Id}"));
        Assert.Equal(2, productAfter.Stock);

        // 관리자 상태 변경(Cancelled)은 재고를 복구한다.
        var secondOrder = await CreateOrderAsync(customer, product.Id, 1);
        var adminCancelledResponse = await PatchJsonAsync(admin, $"/api/orders/{secondOrder.Id}/status", new UpdateOrderStatusRequest { Status = OrderStatus.Cancelled, CancelReason = "관리자 취소" });
        Assert.Equal(HttpStatusCode.OK, adminCancelledResponse.StatusCode);
        var adminCancelled = await ReadAsync<OrderResponse>(adminCancelledResponse);
        Assert.Equal(OrderStatus.Cancelled, adminCancelled.Status);
        Assert.Equal("관리자 취소", adminCancelled.CancelReason);

        var productAfterCancel = await ReadAsync<ProductResponse>(await admin.GetAsync($"/api/products/{product.Id}"));
        Assert.Equal(2, productAfterCancel.Stock);
    }

    [Fact]
    public async Task ValidationAndDomainErrors_ShouldReturnProblemDetailsWithErrorCodes()
    {
        var admin = await CreateAuthenticatedClientAsync(AdminEmail, AdminPassword);
        var customer = await CreateAuthenticatedClientAsync(CustomerEmail, CustomerPassword);

        // 400 검증 실패: 빈 주문 항목
        var emptyOrder = await PostJsonAsync(customer, "/api/orders", new CreateOrderRequest { Items = new List<OrderItemRequest>() });
        Assert.Equal(HttpStatusCode.BadRequest, emptyOrder.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await ReadProblemCodeAsync(emptyOrder));

        // 404 없는 상품
        var missingProduct = await PostJsonAsync(customer, "/api/orders", new CreateOrderRequest
        {
            Items = new List<OrderItemRequest> { new() { ProductId = 987654, Quantity = 1 } }
        });
        Assert.Equal(HttpStatusCode.NotFound, missingProduct.StatusCode);
        Assert.Equal("PRODUCT_NOT_FOUND", await ReadProblemCodeAsync(missingProduct));

        // 409 재고 부족
        var product = await CreateProductAsync(admin, "SKU-IT-VALID-001", stock: 1);
        var insufficient = await PostJsonAsync(customer, "/api/orders", new CreateOrderRequest
        {
            Items = new List<OrderItemRequest> { new() { ProductId = product.Id, Quantity = 2 } }
        });
        Assert.Equal(HttpStatusCode.Conflict, insufficient.StatusCode);
        Assert.Equal("INSUFFICIENT_STOCK", await ReadProblemCodeAsync(insufficient));

        // 409 중복 SKU
        var duplicateSku = await PostJsonAsync(admin, "/api/products", new CreateProductRequest
        {
            Sku = "sku-it-valid-001",
            Name = "중복",
            Category = "테스트",
            Price = 1_000,
            Stock = 1
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicateSku.StatusCode);
        Assert.Equal("SKU_ALREADY_EXISTS", await ReadProblemCodeAsync(duplicateSku));

        // 401 로그인 실패
        var anonymous = _factory.CreateClient();
        var badLogin = await PostJsonAsync(anonymous, "/api/auth/login", new LoginRequest { Email = CustomerEmail, Password = "WrongPassword1" });
        Assert.Equal(HttpStatusCode.Unauthorized, badLogin.StatusCode);
        Assert.Equal("INVALID_CREDENTIALS", await ReadProblemCodeAsync(badLogin));

        // 재고 입고 + 상품 수정
        var restock = await PostJsonAsync(admin, $"/api/products/{product.Id}/stock", new RestockRequest { Quantity = 9 });
        Assert.Equal(HttpStatusCode.OK, restock.StatusCode);
        var restocked = await ReadAsync<ProductResponse>(restock);
        Assert.Equal(10, restocked.Stock);

        var update = await PutJsonAsync(admin, $"/api/products/{product.Id}", new UpdateProductRequest
        {
            Sku = "SKU-IT-VALID-001",
            Name = "수정된 상품명",
            Description = "수정된 설명",
            Category = "테스트",
            Price = 15_000
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await ReadAsync<ProductResponse>(update);
        Assert.Equal("수정된 상품명", updated.Name);
        Assert.Equal(15_000, updated.Price);
        Assert.Equal(10, updated.Stock); // 수정 API는 재고를 바꾸지 않는다

        // 판매 중지(소프트 삭제) 후 고객 조회 404, 관리자는 비활성 포함 조회 가능
        var delete = await admin.DeleteAsync($"/api/products/{product.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        var customerGet = await customer.GetAsync($"/api/products/{product.Id}");
        Assert.Equal(HttpStatusCode.NotFound, customerGet.StatusCode);
        var adminGet = await admin.GetAsync($"/api/products/{product.Id}");
        Assert.Equal(HttpStatusCode.OK, adminGet.StatusCode);

        // 회원가입 + 중복 가입 409
        var register = await PostJsonAsync(anonymous, "/api/auth/register", new RegisterRequest
        {
            Email = "it-new-user@test.local",
            Password = "NewUser1234!",
            Name = "통합테스트회원"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var auth = await ReadAsync<AuthResponse>(register);
        Assert.Equal(UserRole.Customer, auth.User.Role);

        var duplicateRegister = await PostJsonAsync(anonymous, "/api/auth/register", new RegisterRequest
        {
            Email = "IT-NEW-USER@test.local",
            Password = "NewUser1234!",
            Name = "중복회원"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicateRegister.StatusCode);
        Assert.Equal("EMAIL_ALREADY_EXISTS", await ReadProblemCodeAsync(duplicateRegister));
    }

    [Fact]
    public async Task ConcurrentHttpOrders_ShouldNeverOversell()
    {
        var admin = await CreateAuthenticatedClientAsync(AdminEmail, AdminPassword);
        var customer = await CreateAuthenticatedClientAsync(CustomerEmail, CustomerPassword);

        const int initialStock = 5;
        const int concurrentRequests = 12;
        var product = await CreateProductAsync(admin, "SKU-IT-CONC-001", stock: initialStock, price: 5_000);

        // 각 요청은 별도 HttpClient를 사용해 동시에 같은 상품을 주문한다.
        var tasks = Enumerable.Range(0, concurrentRequests).Select(async _ =>
        {
            using var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = customer.DefaultRequestHeaders.Authorization;
            var response = await PostJsonAsync(client, "/api/orders", new CreateOrderRequest
            {
                Items = new List<OrderItemRequest> { new() { ProductId = product.Id, Quantity = 1 } }
            });

            var code = response.IsSuccessStatusCode ? null : await ReadProblemCodeAsync(response);
            return (response.StatusCode, Code: code);
        });

        var results = await Task.WhenAll(tasks);

        var successCount = results.Count(r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(initialStock, successCount);

        var conflicts = results.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();
        Assert.Equal(concurrentRequests - initialStock, conflicts.Count);
        Assert.All(conflicts, c => Assert.True(c.Code is "INSUFFICIENT_STOCK" or "CONCURRENCY_CONFLICT", $"예상치 못한 코드: {c.Code}"));

        // 최종 재고는 정확히 0이고 음수가 되지 않아야 한다.
        var finalProduct = await ReadAsync<ProductResponse>(await admin.GetAsync($"/api/products/{product.Id}"));
        Assert.Equal(0, finalProduct.Stock);
        Assert.Equal(initialStock, finalProduct.Version);

        // 성공한 주문 수만큼만 주문이 생성되어야 한다.
        var allOrders = await ReadAsync<PagedResult<OrderResponse>>(await admin.GetAsync("/api/orders?pageSize=100"));
        var createdForProduct = allOrders.Items.Count(o => o.Items.Any(i => i.ProductId == product.Id));
        Assert.Equal(initialStock, createdForProduct);
    }
}

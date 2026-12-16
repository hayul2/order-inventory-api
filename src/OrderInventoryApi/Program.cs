using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using OrderInventoryApi.Data;
using OrderInventoryApi.Infrastructure;
using OrderInventoryApi.Security;
using OrderInventoryApi.Services;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// 1. 데이터베이스 (EF Core + SQLite)
//    IConfiguration을 DI 시점에 읽어 통합 테스트에서 연결 문자열을 덮어쓸 수 있게 한다.
// ---------------------------------------------------------------------------
builder.Services.AddDbContext<AppDbContext>((serviceProvider, options) =>
{
    var configuration = serviceProvider.GetRequiredService<IConfiguration>();
    var connectionString = configuration.GetConnectionString("DefaultConnection")
                           ?? "Data Source=orderinventory.db";
    options.UseSqlite(connectionString);
});

// ---------------------------------------------------------------------------
// 2. JWT 인증 / 권한
// ---------------------------------------------------------------------------
builder.Services.AddOptions<JwtOptions>()
    .BindConfiguration(JwtOptions.SectionName)
    .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer) && !string.IsNullOrWhiteSpace(o.Audience), "Jwt:Issuer와 Jwt:Audience는 필수입니다.")
    .Validate(o => !string.IsNullOrWhiteSpace(o.Key) && o.Key.Length >= 32, "Jwt:Key는 32자 이상이어야 합니다.")
    .Validate(o => o.ExpiryMinutes > 0, "Jwt:ExpiryMinutes는 1 이상이어야 합니다.")
    .ValidateOnStart();

var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = System.Security.Claims.ClaimTypes.Name,
            RoleClaimType = System.Security.Claims.ClaimTypes.Role
        };

        // 인증(401)/인가(403) 실패도 ProblemDetails(JSON) 형식으로 통일한다.
        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/problem+json";
                await context.Response.WriteAsJsonAsync(new
                {
                    type = "https://tools.ietf.org/html/rfc9110#section-15.5.2",
                    title = "인증이 필요합니다.",
                    status = StatusCodes.Status401Unauthorized,
                    detail = "Authorization: Bearer {JWT} 헤더에 유효한 액세스 토큰을 전달해 주세요. 토큰이 만료되었거나 서명이 올바르지 않습니다.",
                    instance = context.Request.Path.Value,
                    code = "UNAUTHORIZED",
                    traceId = context.HttpContext.TraceIdentifier
                });
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/problem+json";
                await context.Response.WriteAsJsonAsync(new
                {
                    type = "https://tools.ietf.org/html/rfc9110#section-15.5.4",
                    title = "접근 권한이 없습니다.",
                    status = StatusCodes.Status403Forbidden,
                    detail = "이 요청을 수행할 권한(Role)이 없습니다.",
                    instance = context.Request.Path.Value,
                    code = "FORBIDDEN",
                    traceId = context.HttpContext.TraceIdentifier
                });
            }
        };
    });

builder.Services.AddAuthorization();

// ---------------------------------------------------------------------------
// 3. 애플리케이션 서비스 (Controller → Service → DbContext 계층 분리)
// ---------------------------------------------------------------------------
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IOrderService, OrderService>();

// ---------------------------------------------------------------------------
// 4. Web API / 예외 처리 / Swagger
// ---------------------------------------------------------------------------
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Enum(OrderStatus, UserRole)을 문자열로 직렬화한다. (예: "Pending")
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

// 모델 바인딩/유효성 검증 실패(400)도 동일한 ProblemDetails 형식으로 반환한다.
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var problemDetails = new ValidationProblemDetails(context.ModelState)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "입력값 검증에 실패했습니다.",
            Detail = "요청 본문 또는 파라미터의 유효성을 확인해 주세요.",
            Instance = context.HttpContext.Request.Path
        };
        problemDetails.Extensions["code"] = "VALIDATION_FAILED";
        problemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;

        return new BadRequestObjectResult(problemDetails)
        {
            ContentTypes = { "application/problem+json" }
        };
    };
});

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "OrderInventoryApi",
        Version = "v1",
        Description = "주문·재고 관리 REST API — ASP.NET Core 8 + EF Core(SQLite) + JWT + 낙관적 동시성 제어 포트폴리오 프로젝트"
    });

    // XML 주석(/// <summary>)을 Swagger 문서에 포함한다.
    var xmlFileName = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlFilePath = Path.Combine(AppContext.BaseDirectory, xmlFileName);
    if (File.Exists(xmlFilePath))
    {
        options.IncludeXmlComments(xmlFilePath, includeControllerXmlComments: true);
    }

    // Swagger UI 우측 상단 Authorize 버튼 — 로그인 응답의 accessToken을 입력하면 모든 요청에 Bearer 토큰이 붙는다.
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "POST /api/auth/login 응답의 accessToken 값을 입력하세요. (Swagger UI가 'Bearer ' 접두사를 자동으로 붙입니다.)"
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// ---------------------------------------------------------------------------
// 5. 데이터베이스 초기화 및 시드 데이터
// ---------------------------------------------------------------------------
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
    var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();
    await DbInitializer.InitializeAsync(db, passwordHasher, timeProvider);
}

// ---------------------------------------------------------------------------
// 6. 미들웨어 파이프라인
// ---------------------------------------------------------------------------
app.UseExceptionHandler();

app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "OrderInventoryApi v1");
    options.DocumentTitle = "OrderInventoryApi — Swagger UI";
});

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "OrderInventoryApi", timestamp = DateTimeOffset.UtcNow }))
    .ExcludeFromDescription();

app.Run();

/// <summary>WebApplicationFactory 기반 통합 테스트에서 진입점을 참조하기 위한 선언</summary>
public partial class Program
{
}

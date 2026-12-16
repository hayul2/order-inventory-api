using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderInventoryApi.Common.Exceptions;

namespace OrderInventoryApi.Infrastructure;

/// <summary>
/// 전역 예외 처리기(IExceptionHandler).
/// 모든 비즈니스 예외와 처리되지 않은 예외를 RFC 7807 ProblemDetails 형식으로 통일해 반환한다.
/// 응답 본문에는 errorCode(code), traceId가 함께 포함된다.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetailsService;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(
        IProblemDetailsService problemDetailsService,
        IHostEnvironment environment,
        ILogger<GlobalExceptionHandler> logger)
    {
        _problemDetailsService = problemDetailsService;
        _environment = environment;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, code, title, detail) = MapException(exception);

        if (status >= StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(exception, "처리되지 않은 예외 발생: {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            _logger.LogWarning(
                "비즈니스 예외 처리: {ErrorCode} ({StatusCode}) {Method} {Path} - {Message}",
                code, status, httpContext.Request.Method, httpContext.Request.Path, detail);
        }

        httpContext.Response.StatusCode = status;

        var problemDetails = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        };
        problemDetails.Extensions["code"] = code;
        problemDetails.Extensions["traceId"] = httpContext.TraceIdentifier;

        if (status >= StatusCodes.Status500InternalServerError && _environment.IsDevelopment())
        {
            problemDetails.Extensions["exception"] = exception.ToString();
        }

        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problemDetails,
            Exception = exception
        });
    }

    private static (int Status, string Code, string Title, string Detail) MapException(Exception exception) => exception switch
    {
        AppException appException => (
            appException.StatusCode,
            appException.ErrorCode,
            appException.Title,
            appException.Message),

        DbUpdateConcurrencyException => (
            StatusCodes.Status409Conflict,
            "CONCURRENCY_CONFLICT",
            "동시성 충돌이 발생했습니다.",
            "다른 요청에 의해 데이터가 먼저 변경되었습니다. 다시 시도해 주세요."),

        BadHttpRequestException => (
            StatusCodes.Status400BadRequest,
            "BAD_REQUEST",
            "잘못된 요청입니다.",
            "요청 형식(JSON 등)이 올바르지 않습니다."),

        _ => (
            StatusCodes.Status500InternalServerError,
            "INTERNAL_SERVER_ERROR",
            "서버 내부 오류가 발생했습니다.",
            "요청을 처리하는 중 예기치 않은 오류가 발생했습니다.")
    };
}

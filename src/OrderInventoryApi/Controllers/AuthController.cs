using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderInventoryApi.Common.Extensions;
using OrderInventoryApi.Dtos.Auth;
using OrderInventoryApi.Services;

namespace OrderInventoryApi.Controllers;

/// <summary>회원가입 / 로그인 / 내 정보 API</summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
[Tags("Auth — 인증")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    /// <summary>회원가입 후 JWT 액세스 토큰을 발급합니다. (기본 역할: Customer)</summary>
    /// <remarks>
    /// 비밀번호는 8자 이상이며 영문과 숫자를 모두 포함해야 합니다.
    /// 관리자 계정은 시드 데이터(admin@orderinventory.local / Admin1234!)로 제공됩니다.
    /// </remarks>
    /// <response code="201">가입 성공 — JWT 토큰과 회원 정보 반환</response>
    /// <response code="400">입력값 검증 실패 또는 비밀번호 규칙 미충족(WEAK_PASSWORD)</response>
    /// <response code="409">이미 가입된 이메일(EMAIL_ALREADY_EXISTS)</response>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        var response = await _authService.RegisterAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, response);
    }

    /// <summary>이메일과 비밀번호로 로그인하여 JWT 액세스 토큰을 발급합니다.</summary>
    /// <response code="200">로그인 성공 — JWT 토큰 반환</response>
    /// <response code="400">입력값 검증 실패</response>
    /// <response code="401">이메일 또는 비밀번호 불일치(INVALID_CREDENTIALS)</response>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var response = await _authService.LoginAsync(request, cancellationToken);
        return Ok(response);
    }

    /// <summary>현재 로그인한 회원의 정보를 조회합니다.</summary>
    /// <response code="200">회원 정보</response>
    /// <response code="401">인증 토큰 없음 또는 만료</response>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserResponse>> Me(CancellationToken cancellationToken)
    {
        var response = await _authService.GetMeAsync(User.GetUserId(), cancellationToken);
        return Ok(response);
    }
}

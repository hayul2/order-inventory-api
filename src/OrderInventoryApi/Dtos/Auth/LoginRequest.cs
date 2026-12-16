using System.ComponentModel.DataAnnotations;

namespace OrderInventoryApi.Dtos.Auth;

/// <summary>로그인 요청</summary>
public class LoginRequest
{
    /// <summary>가입 이메일</summary>
    [Required(ErrorMessage = "이메일은 필수입니다.")]
    [EmailAddress(ErrorMessage = "이메일 형식이 올바르지 않습니다.")]
    public string Email { get; set; } = string.Empty;

    /// <summary>비밀번호</summary>
    [Required(ErrorMessage = "비밀번호는 필수입니다.")]
    public string Password { get; set; } = string.Empty;
}

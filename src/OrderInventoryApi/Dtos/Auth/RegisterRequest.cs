using System.ComponentModel.DataAnnotations;

namespace OrderInventoryApi.Dtos.Auth;

/// <summary>회원가입 요청</summary>
public class RegisterRequest
{
    /// <summary>로그인 이메일</summary>
    [Required(ErrorMessage = "이메일은 필수입니다.")]
    [EmailAddress(ErrorMessage = "이메일 형식이 올바르지 않습니다.")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    /// <summary>비밀번호(8자 이상, 영문과 숫자 포함)</summary>
    [Required(ErrorMessage = "비밀번호는 필수입니다.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "비밀번호는 8자 이상 100자 이하여야 합니다.")]
    public string Password { get; set; } = string.Empty;

    /// <summary>이름</summary>
    [Required(ErrorMessage = "이름은 필수입니다.")]
    [StringLength(100, MinimumLength = 1, ErrorMessage = "이름은 1자 이상 100자 이하여야 합니다.")]
    public string Name { get; set; } = string.Empty;
}

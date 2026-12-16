using OrderInventoryApi.Domain.Enums;

namespace OrderInventoryApi.Domain.Entities;

/// <summary>서비스 회원</summary>
public class User
{
    public int Id { get; set; }

    /// <summary>로그인 이메일(소문자로 정규화하여 저장, 유니크)</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>PBKDF2-SHA256 해시(평문 비밀번호는 저장하지 않음)</summary>
    public string PasswordHash { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.Customer;

    public DateTimeOffset CreatedAt { get; set; }

    public ICollection<Order> Orders { get; set; } = new List<Order>();
}

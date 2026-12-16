using OrderInventoryApi.Domain.Entities;
using OrderInventoryApi.Domain.Enums;

namespace OrderInventoryApi.Dtos.Auth;

/// <summary>회원 정보 응답(비밀번호 해시는 절대 포함하지 않는다)</summary>
public class UserResponse
{
    public int Id { get; set; }

    public string Email { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public UserRole Role { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public static UserResponse From(User user) => new()
    {
        Id = user.Id,
        Email = user.Email,
        Name = user.Name,
        Role = user.Role,
        CreatedAt = user.CreatedAt
    };
}

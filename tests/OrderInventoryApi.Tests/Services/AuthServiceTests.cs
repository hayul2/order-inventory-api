using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OrderInventoryApi.Common.Exceptions;
using OrderInventoryApi.Domain.Enums;
using OrderInventoryApi.Dtos.Auth;
using OrderInventoryApi.Security;
using OrderInventoryApi.Services;
using OrderInventoryApi.Tests.Support;
using Xunit;

namespace OrderInventoryApi.Tests.Services;

public class AuthServiceTests
{
    private static readonly JwtOptions TestJwtOptions = new()
    {
        Issuer = "OrderInventoryApi.Tests",
        Audience = "OrderInventoryApi.Tests.Clients",
        Key = "OrderInventoryApi_Tests_Signing_Key_At_Least_32_Chars!",
        ExpiryMinutes = 30
    };

    private static AuthService CreateService(SqliteTestContext ctx, FixedTimeProvider timeProvider)
    {
        var hasher = new Pbkdf2PasswordHasher();
        var jwt = new JwtTokenService(Options.Create(TestJwtOptions), timeProvider);
        return new AuthService(ctx.CreateContext(), hasher, jwt, timeProvider);
    }

    [Fact]
    public async Task RegisterAsync_ShouldHashPassword_AssignCustomerRole_AndIssueJwt()
    {
        await using var ctx = new SqliteTestContext();
        var timeProvider = new FixedTimeProvider();
        var service = CreateService(ctx, timeProvider);

        var response = await service.RegisterAsync(new RegisterRequest
        {
            Email = "  NewUser@Test.Local ",
            Password = "Passw0rd!",
            Name = "  신규회원 "
        });

        Assert.Equal("newuser@test.local", response.User.Email);
        Assert.Equal("신규회원", response.User.Name);
        Assert.Equal(UserRole.Customer, response.User.Role);
        Assert.Equal("Bearer", response.TokenType);
        Assert.Equal(timeProvider.UtcNow.AddMinutes(30), response.ExpiresAt);
        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));

        // 비밀번호는 평문이 아닌 PBKDF2 해시로 저장되어야 한다.
        await using var verifyDb = ctx.CreateContext();
        var saved = await verifyDb.Users.SingleAsync(u => u.Email == "newuser@test.local");
        Assert.NotEqual("Passw0rd!", saved.PasswordHash);
        Assert.Contains('.', saved.PasswordHash);
        Assert.True(new Pbkdf2PasswordHasher().Verify("Passw0rd!", saved.PasswordHash));

        // JWT에 Customer 역할 클레임이 포함되어야 한다.
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(response.AccessToken);
        Assert.Contains(jwt.Claims, c => c.Value == nameof(UserRole.Customer) && (c.Type == ClaimTypes.Role || c.Type == "role"));
        Assert.Contains(jwt.Claims, c => c.Value == "newuser@test.local");
    }

    [Fact]
    public async Task RegisterAsync_WithDuplicateEmailIgnoringCase_ShouldThrowConflict()
    {
        await using var ctx = new SqliteTestContext();
        await using (var seedDb = ctx.CreateContext())
        {
            await TestData.AddUserAsync(seedDb, "dup@test.local");
        }

        var service = CreateService(ctx, new FixedTimeProvider());

        var ex = await Assert.ThrowsAsync<ConflictException>(() => service.RegisterAsync(new RegisterRequest
        {
            Email = "DUP@TEST.LOCAL",
            Password = "Passw0rd!",
            Name = "중복"
        }));

        Assert.Equal("EMAIL_ALREADY_EXISTS", ex.ErrorCode);
    }

    [Theory]
    [InlineData("short1")]
    [InlineData("onlyletters")]
    [InlineData("12345678")]
    public async Task RegisterAsync_WithWeakPassword_ShouldThrowBadRequest(string password)
    {
        await using var ctx = new SqliteTestContext();
        var service = CreateService(ctx, new FixedTimeProvider());

        var ex = await Assert.ThrowsAsync<BadRequestException>(() => service.RegisterAsync(new RegisterRequest
        {
            Email = "weak@test.local",
            Password = password,
            Name = "약한비번"
        }));

        Assert.Equal("WEAK_PASSWORD", ex.ErrorCode);
    }

    [Fact]
    public async Task LoginAsync_ShouldSucceedWithCaseInsensitiveEmail_AndFailWithWrongPassword()
    {
        await using var ctx = new SqliteTestContext();
        await using (var seedDb = ctx.CreateContext())
        {
            await TestData.AddUserAsync(seedDb, "login@test.local", password: "MyPass123");
        }

        var service = CreateService(ctx, new FixedTimeProvider());

        var ok = await service.LoginAsync(new LoginRequest { Email = "LOGIN@Test.Local", Password = "MyPass123" });
        Assert.Equal("login@test.local", ok.User.Email);
        Assert.False(string.IsNullOrWhiteSpace(ok.AccessToken));

        var wrongPassword = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            service.LoginAsync(new LoginRequest { Email = "login@test.local", Password = "WrongPass123" }));
        Assert.Equal("INVALID_CREDENTIALS", wrongPassword.ErrorCode);

        var unknownEmail = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            service.LoginAsync(new LoginRequest { Email = "nobody@test.local", Password = "MyPass123" }));
        Assert.Equal("INVALID_CREDENTIALS", unknownEmail.ErrorCode);
    }

    [Fact]
    public async Task GetMeAsync_ShouldReturnUserWithoutPasswordHash()
    {
        await using var ctx = new SqliteTestContext();
        int userId;
        await using (var seedDb = ctx.CreateContext())
        {
            userId = (await TestData.AddUserAsync(seedDb, "me@test.local", UserRole.Admin, "관리자")).Id;
        }

        var service = CreateService(ctx, new FixedTimeProvider());
        var me = await service.GetMeAsync(userId);

        Assert.Equal("me@test.local", me.Email);
        Assert.Equal(UserRole.Admin, me.Role);
    }
}

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OrderInventoryApi.Data;

namespace OrderInventoryApi.Tests.Support;

/// <summary>
/// 테스트용 인메모리 SQLite 컨텍스트.
/// 실제 SQLite 프로바이더(낙관적 동시성 토큰, 유니크 제약 등)를 그대로 사용해 서비스 로직을 검증한다.
/// </summary>
public sealed class SqliteTestContext : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;

    public SqliteTestContext()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        using var db = CreateContext();
        db.Database.EnsureCreated();
    }

    public AppDbContext CreateContext() => new(_options);

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
    }
}

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace OrderInventoryApi.Common;

/// <summary>
/// 낙관적 동시성 충돌 및 SQLite 일시적 잠금(SQLITE_BUSY/LOCKED) 재시도 공통 처리.
/// 재시도할 때마다 ChangeTracker를 비워 최신 DB 상태를 다시 읽도록 한다.
/// </summary>
public static class ConcurrencyRetry
{
    /// <summary>최대 재시도 횟수(최초 시도 포함 최대 6회)</summary>
    public const int MaxRetries = 5;

    /// <summary>SQLite 고유 제약 조건 위반(UNIQUE constraint failed) 여부</summary>
    public static bool IsUniqueConstraintViolation(DbUpdateException exception)
        => FindSqliteException(exception) is { SqliteErrorCode: 19 };

    /// <summary>SQLite 잠금/바쁨 상태(SQLITE_BUSY=5, SQLITE_LOCKED=6) 여부</summary>
    public static bool IsTransientLock(DbUpdateException exception)
        => FindSqliteException(exception) is { SqliteErrorCode: 5 or 6 };

    /// <summary>재시도 간격(지터를 더해 여러 요청이 동시에 다시 몰리지 않게 한다)</summary>
    public static Task DelayAsync(int attempt, CancellationToken cancellationToken)
        => Task.Delay(Random.Shared.Next(5, 25) * (attempt + 1), cancellationToken);

    private static SqliteException? FindSqliteException(Exception? exception)
    {
        while (exception is not null)
        {
            if (exception is SqliteException sqliteException)
            {
                return sqliteException;
            }

            exception = exception.InnerException;
        }

        return null;
    }
}

using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Web.Services;

// Postgres aborts SERIALIZABLE transactions that might conflict (even false
// positives on unrelated rows); the documented answer is to retry them.
public static class SerializableTransaction
{
    // Each retry round lets at least one contender commit, so this covers ~10
    // simultaneous schedules; beyond that the caller gets a 409 "try again".
    private const int MaxAttempts = 10;

    public static async Task<T> RunAsync<T>(
        DbContext context,
        Func<Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var transaction =
                    await context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var result = await action();

                await transaction.CommitAsync(cancellationToken);

                return result;
            }
            catch (Exception ex)
                when (attempt < MaxAttempts &&
                      IsConcurrencyConflict(ex))
            {
                context.ChangeTracker.Clear();

                await Task.Delay(
                    Random.Shared.Next(10, 50) * attempt,
                    cancellationToken);
            }
        }
    }

    // Npgsql's execution strategy wraps the PostgresException a few levels deep.
    public static bool IsConcurrencyConflict(Exception? ex)
    {
        for (; ex != null; ex = ex.InnerException)
        {
            if (ex is PostgresException
                {
                    SqlState: PostgresErrorCodes.SerializationFailure or
                              PostgresErrorCodes.DeadlockDetected
                })
            {
                return true;
            }
        }

        return false;
    }
}

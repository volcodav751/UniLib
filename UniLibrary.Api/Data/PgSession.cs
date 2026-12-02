using Npgsql;
using NpgsqlTypes;

namespace UniLibrary.Api.Data;

// One connection per request, opened on first use. All commands inside Atomic share its transaction.
public sealed class PgSession(NpgsqlDataSource source) : IDisposable
{
    private NpgsqlConnection? connection;
    private NpgsqlTransaction? transaction;

    public NpgsqlCommand Command(string sql, params (string Name, object? Value)[] parameters)
    {
        connection ??= source.OpenConnection();
        var cmd = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            if (value is null)
                cmd.Parameters.Add(name, NpgsqlDbType.Unknown).Value = DBNull.Value;
            else
                cmd.Parameters.AddWithValue(name, value);
        }
        return cmd;
    }

    public object? Scalar(string sql, params (string Name, object? Value)[] args)
    {
        using var command = Command(sql, args);
        return command.ExecuteScalar();
    }

    public int Execute(string sql, params (string Name, object? Value)[] args)
    {
        using var command = Command(sql, args);
        return command.ExecuteNonQuery();
    }

    public T Atomic<T>(Func<T> action)
    {
        connection ??= source.OpenConnection();
        using var tx = connection.BeginTransaction();
        transaction = tx;
        try
        {
            var result = action();
            tx.Commit();
            return result;
        }
        finally { transaction = null; }
    }

    public bool LockBook(int id) =>
        Scalar("SELECT id FROM books WHERE id=@id FOR UPDATE", ("id", id)) is int;

    public int Snapshot(int? userId, string name, string? email = null, string? group = null)
    {
        var args = new (string, object?)[] { ("u",userId), ("n",name), ("e",email), ("g",group) };
        if (Scalar("""
            SELECT id FROM person_snapshots WHERE user_id IS NOT DISTINCT FROM @u
              AND full_name=@n AND email IS NOT DISTINCT FROM @e
              AND reader_group IS NOT DISTINCT FROM @g ORDER BY id LIMIT 1
            """, args) is int id) return id;
        return (int)Scalar("""
            INSERT INTO person_snapshots(user_id,full_name,email,reader_group)
            VALUES (@u,@n,@e,@g) RETURNING id
            """, args)!;
    }

    public void Dispose() => connection?.Dispose();
}

using UniLibrary.Api.Data;
using UniLibrary.Api.Interfaces;
using UniLibrary.Api.Models;

namespace UniLibrary.Api.Repos;

public sealed class UserRepository(PgSession db) : IUserRepository
{
    private List<AppUser> Find(string predicate, params (string, object?)[] args)
    {
        using var cmd = db.Command("SELECT * FROM user_profiles " + predicate, args);
        using var row = cmd.ExecuteReader();
        var users = new List<AppUser>();
        while (row.Read())
            users.Add(new AppUser { Id=(int)row["id"], FullName=(string)row["full_name"], Email=(string)row["email"],
                PasswordHash=(string)row["password_hash"], Role=(string)row["role"], CreatedAt=(DateTime)row["created_at"],
                IsApproved=(bool)row["is_approved"], ApprovedAt=row["approved_at"] as DateTime?,
                ApprovedByUserId=row["approved_by_user_id"] as int?, ApprovedByFullName=row["approved_by_full_name"] as string });
        return users;
    }
    public List<AppUser> GetAll() => Find("ORDER BY id");
    public AppUser? GetById(int id) => Find("WHERE id=@id", ("id",id)).SingleOrDefault();
    public AppUser? GetByEmail(string email) => Find("WHERE lower(email)=lower(@email)", ("email",email)).SingleOrDefault();
    public bool EmailExists(string email) => (bool)db.Scalar("SELECT EXISTS(SELECT 1 FROM users WHERE lower(email)=lower(@email))", ("email",email))!;
    public int CountAdmins() => (int)db.Scalar("SELECT count(*)::int FROM users WHERE role='Admin'")!;

    public void Add(AppUser u)
    {
        u.Id = (int)db.Scalar("""
            INSERT INTO users(full_name,email,password_hash,role,created_at)
            VALUES (@name,@email,@hash,@role,@created) RETURNING id
            """, ("name",u.FullName), ("email",u.Email), ("hash",u.PasswordHash),
            ("role",u.Role), ("created",u.CreatedAt.ToUniversalTime()))!;
        if (u.IsApproved) Update(u);
    }

    public void Update(AppUser u)
    {
        int? snapshot = u.ApprovedByUserId.HasValue || u.ApprovedByFullName is not null
            ? db.Snapshot(u.ApprovedByUserId,u.ApprovedByFullName ?? "") : null;
        db.Execute("""
            INSERT INTO user_approvals(user_id,approved_by_snapshot_id,approved_at) VALUES(@user,@by,@time)
            ON CONFLICT (user_id) DO NOTHING
            """, ("user",u.Id), ("by",snapshot), ("time",u.ApprovedAt?.ToUniversalTime()));
    }
    public bool Delete(int id) => db.Execute("DELETE FROM users WHERE id=@id", ("id",id)) != 0;
}

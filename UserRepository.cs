using Microsoft.EntityFrameworkCore;

namespace QuizDemo;

public interface IUserRepository
{
    Task<User?> GetUserAsync(int id, CancellationToken ct);
    Task<(User? User, List<Role> Roles)> GetUserAndRolesParallelAsync(int userId, CancellationToken ct);
    Task<User?> GetUserAndRolesSingleQueryAsync(int userId, CancellationToken ct);
    Task<bool> EmailExistsAsync(string email, CancellationToken ct);
}

public sealed class UserRepository(IDbContextFactory<AppDbContext> dbFactory) : IUserRepository
{
    // Pregunta 1: método asíncrono listo para ser esperado con `await` (nunca `.Result`).
    public async Task<User?> GetUserAsync(int id, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == id, ct);
    }

    // Preguntas 2 y 3: cada consulta paralela usa su propio DbContext vía factory.
    public async Task<(User? User, List<Role> Roles)> GetUserAndRolesParallelAsync(int userId, CancellationToken ct)
    {
        await using var userDb = await dbFactory.CreateDbContextAsync(ct);
        await using var rolesDb = await dbFactory.CreateDbContextAsync(ct);

        Task<User?> userTask = userDb.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, ct);

        Task<List<Role>> rolesTask = rolesDb.Roles
            .AsNoTracking()
            .Where(r => r.UserId == userId)
            .ToListAsync(ct);

        await Task.WhenAll(userTask, rolesTask);

        return (await userTask, await rolesTask);
    }

    // Pregunta 3 (alternativa): consolidar en una sola consulta con un solo DbContext.
    public async Task<User?> GetUserAndRolesSingleQueryAsync(int userId, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Users
            .AsNoTracking()
            .Include(u => u.Roles)
            .SingleOrDefaultAsync(u => u.Id == userId, ct);
    }

    public async Task<bool> EmailExistsAsync(string email, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Users
            .AsNoTracking()
            .AnyAsync(u => u.Email == email, ct);
    }
}

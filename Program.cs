using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuizDemo;

var services = new ServiceCollection();

services.AddPooledDbContextFactory<AppDbContext>(options =>
    options.UseInMemoryDatabase("QuizDemoDb"));

services.AddScoped<IUserRepository, UserRepository>();
services.AddTransient<CreateUserRequestValidator>();
services.AddTransient<CreateOrderRequestValidator>();

using var provider = services.BuildServiceProvider();
using var scope = provider.CreateScope();

var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
await using (var seedDb = await factory.CreateDbContextAsync())
{
    seedDb.Users.Add(new User
    {
        Id = 1,
        Email = "ana@example.com",
        Roles = [new Role { Id = 10, UserId = 1, Name = "Admin" }]
    });
    seedDb.Roles.Add(new Role { Id = 11, UserId = 1, Name = "Editor" });
    await seedDb.SaveChangesAsync();
}

using var cts = new CancellationTokenSource();
var repo = scope.ServiceProvider.GetRequiredService<IUserRepository>();

// P1: await en lugar de .Result
var user = await repo.GetUserAsync(1, cts.Token);
Console.WriteLine($"P1 - Usuario obtenido con await: {user?.Email}");

// P2 y P3: consultas paralelas con contextos separados vía factory
var (parallelUser, roles) = await repo.GetUserAndRolesParallelAsync(1, cts.Token);
Console.WriteLine($"P2/P3 - Paralelo seguro: {parallelUser?.Email}, roles: {roles.Count}");

// P4: validación asíncrona con MustAsync
var userValidator = scope.ServiceProvider.GetRequiredService<CreateUserRequestValidator>();
var duplicateResult = await userValidator.ValidateAsync(
    new CreateUserRequest { Email = "ana@example.com" },
    cts.Token);
Console.WriteLine($"P4 - Correo duplicado válido?: {duplicateResult.IsValid} -> {duplicateResult.Errors.FirstOrDefault()?.ErrorMessage}");

// P5: validación de elementos en colección anidada con RuleForEach
var orderValidator = scope.ServiceProvider.GetRequiredService<CreateOrderRequestValidator>();
var invalidOrderResult = await orderValidator.ValidateAsync(
    new CreateOrderRequest
    {
        Lines = [new CreateOrderLineRequest { ProductId = 0, Amount = -5m }]
    },
    cts.Token);
Console.WriteLine($"P5 - Orden con línea inválida válida?: {invalidOrderResult.IsValid}, errores: {invalidOrderResult.Errors.Count}");

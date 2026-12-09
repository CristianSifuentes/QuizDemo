# QuizDemo

Aplicación de consola en .NET 11 que responde, con código ejecutable, cinco preguntas de un quiz sobre programación asíncrona, concurrencia en EF Core y FluentValidation.

## Requisitos y ejecución

- SDK de .NET 11
- Paquetes: `Microsoft.EntityFrameworkCore.InMemory` 11.0.1 y `FluentValidation` 12.2.0

```bash
dotnet run
```

Salida esperada:

```
P1 - Usuario obtenido con await: ana@example.com
P2/P3 - Paralelo seguro: ana@example.com, roles: 2
P4 - Correo duplicado válido?: False -> Email already exists.
P5 - Orden con línea inválida válida?: False, errores: 2
```

La base de datos es en memoria. Al arrancar, [Program.cs](Program.cs) inserta el usuario `ana@example.com` con dos roles: uno se agrega a través de la navegación `User.Roles` (Id 10) y el otro directamente en `Roles` (Id 11).

## Estructura

| Archivo | Contenido |
|---|---|
| [Program.cs](Program.cs) | Configuración de dependencias, datos iniciales y ejecución de cada pregunta |
| [AppDbContext.cs](AppDbContext.cs) | `DbContext` con `Users` y `Roles` |
| [Models.cs](Models.cs) | Entidades y objetos de petición |
| [UserRepository.cs](UserRepository.cs) | Consultas de las preguntas 1, 2 y 3 |
| [Validators.cs](Validators.cs) | Validadores de las preguntas 4 y 5 |

---

## P1: `await` en lugar de `.Result`

**Dónde:** [Program.cs](Program.cs) (`GetUserAsync`) y `GetUserAsync` en [UserRepository.cs](UserRepository.cs)

```csharp
var user = await repo.GetUserAsync(1, cts.Token);   // ✅
var user = repo.GetUserAsync(1, cts.Token).Result;  // ❌
```

**Respuesta:** un método asíncrono se espera con `await`, nunca con `.Result` ni `.Wait()`.

**Por qué:**

- `.Result` bloquea el hilo mientras espera la E/S, y así se pierde la ventaja de lo asíncrono. Con carga, esto agota el thread pool.
- Donde hay un `SynchronizationContext` (aplicaciones de UI o ASP.NET clásico) puede causar un **deadlock**: el hilo bloqueado es el mismo que la continuación necesita para terminar.
- Envuelve las excepciones en `AggregateException`, mientras que `await` lanza la excepción original.

El repositorio es asíncrono en toda la cadena: `CreateDbContextAsync`, `SingleOrDefaultAsync` y `await using` para liberar el contexto. Todos los métodos reciben el `CancellationToken` y lo pasan a EF Core.

---

## P2: consultas paralelas y la seguridad de hilos de `DbContext`

**Dónde:** `GetUserAndRolesParallelAsync` en [UserRepository.cs](UserRepository.cs) y el registro de `AddPooledDbContextFactory` en [Program.cs](Program.cs)

**Respuesta:** `DbContext` **no es thread-safe**. Si se lanzan dos consultas a la vez sobre la misma instancia, EF Core lanza:

> `InvalidOperationException: A second operation was started on this context instance before a previous operation completed.`

Este es el código incorrecto:

```csharp
var userTask  = db.Users.SingleOrDefaultAsync(...);
var rolesTask = db.Roles.Where(...).ToListAsync();   // mismo db → excepción
await Task.WhenAll(userTask, rolesTask);
```

La solución es que cada tarea use su propio contexto, creado con `IDbContextFactory<AppDbContext>`:

```csharp
await using var userDb  = await dbFactory.CreateDbContextAsync(ct);
await using var rolesDb = await dbFactory.CreateDbContextAsync(ct);
```

`AddPooledDbContextFactory` reutiliza las instancias de contexto desde un pool en vez de crear una nueva cada vez.

Después de `await Task.WhenAll(...)`, hacer `await userTask` no espera nada, porque la tarea ya terminó. Es la forma limpia de leer el resultado sin usar `.Result`.

---

## P3: alternativa con una sola consulta

**Dónde:** `GetUserAndRolesSingleQueryAsync` en [UserRepository.cs](UserRepository.cs)

```csharp
db.Users.AsNoTracking().Include(u => u.Roles).SingleOrDefaultAsync(u => u.Id == userId, ct);
```

**Respuesta:** muchas veces no hace falta paralelizar. Si los datos están relacionados, una consulta con `Include` usa un solo contexto y una sola conexión, y evita el problema de concurrencia.

| Enfoque | Cuándo conviene | Coste |
|---|---|---|
| Consultas paralelas (P2) | Consultas independientes y lentas | Un contexto y una conexión por consulta |
| Una consulta con `Include` (P3) | Datos relacionados del mismo agregado | Un contexto y una conexión |

Este método está en el repositorio como respuesta alternativa, pero `Program.cs` no lo llama.

---

## P4: validación asíncrona con `MustAsync`

**Dónde:** `CreateUserRequestValidator` en [Validators.cs](Validators.cs)

```csharp
RuleFor(x => x.Email)
    .NotEmpty()
    .EmailAddress()
    .MustAsync(async (email, ct) => !await repo.EmailExistsAsync(email, ct))
    .WithMessage("Email already exists.");
```

**Respuesta:** si una regla necesita E/S, como comprobar en la base de datos si el email ya existe, se usa `MustAsync`, se le pasa el `CancellationToken` y el validador se ejecuta con `ValidateAsync`.

**Por qué:**

- Si se llama a `Validate()` en un validador con reglas asíncronas, FluentValidation lanza `AsyncValidatorInvokedSynchronouslyException`.
- El token de `ValidateAsync(request, cts.Token)` llega al delegado como `ct` y de ahí a la consulta de EF Core, así que cancelar la validación también cancela la consulta.
- El validador recibe `IUserRepository` por constructor, por eso se registra en el contenedor de dependencias y se resuelve desde un `scope`.

**Resultado:** `False -> Email already exists.`, porque `ana@example.com` ya existe en los datos iniciales.

**Mejora posible:** con un email vacío, la regla sigue evaluando `EmailAddress` y `MustAsync`, y consulta la base de datos sin necesidad. Si se añade `.Cascade(CascadeMode.Stop)` al inicio de la regla, la validación se detiene en el primer fallo.

---

## P5: validar los elementos de una colección con `RuleForEach`

**Dónde:** `CreateOrderRequestValidator` y `CreateOrderLineRequestValidator` en [Validators.cs](Validators.cs)

```csharp
RuleFor(x => x.Lines).NotNull().NotEmpty();                                     // la colección
RuleForEach(x => x.Lines).SetValidator(new CreateOrderLineRequestValidator());  // cada elemento
```

**Respuesta:** `RuleFor` sobre una lista valida la lista en sí, por ejemplo que no esté vacía. Para validar cada elemento se usa `RuleForEach`, y `SetValidator` reutiliza el validador del tipo hijo.

**Resultado:** `False, errores: 2`. La única línea del pedido tiene dos errores:

- `ProductId = 0` no cumple `GreaterThan(0)`
- `Amount = -5` no cumple `GreaterThan(0)`

Los errores incluyen la ruta del elemento, por ejemplo `Lines[0].ProductId`, así que se sabe qué línea falló. Otra opción es `RuleForEach(...).ChildRules(line => ...)`, que define las reglas en línea sin crear una clase aparte.

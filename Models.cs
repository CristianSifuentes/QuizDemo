namespace QuizDemo;

public sealed class User
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public List<Role> Roles { get; set; } = [];
}

public sealed class Role
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class CreateUserRequest
{
    public string Email { get; init; } = string.Empty;
}

public sealed class CreateOrderRequest
{
    public List<CreateOrderLineRequest> Lines { get; init; } = [];
}

public sealed class CreateOrderLineRequest
{
    public int ProductId { get; init; }
    public decimal Amount { get; init; }
}

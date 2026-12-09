using FluentValidation;

namespace QuizDemo;

// Pregunta 4: validación asíncrona con `MustAsync` y propagación de `CancellationToken`.
public sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator(IUserRepository repo)
    {
        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MustAsync(async (email, ct) => !await repo.EmailExistsAsync(email, ct))
            .WithMessage("Email already exists.");
    }
}

public sealed class CreateOrderLineRequestValidator : AbstractValidator<CreateOrderLineRequest>
{
    public CreateOrderLineRequestValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);
        RuleFor(x => x.Amount).GreaterThan(0);
    }
}

// Pregunta 5: valida la colección y aplica el validador hijo a cada elemento con `RuleForEach`.
public sealed class CreateOrderRequestValidator : AbstractValidator<CreateOrderRequest>
{
    public CreateOrderRequestValidator()
    {
        RuleFor(x => x.Lines)
            .NotNull()
            .NotEmpty();

        RuleForEach(x => x.Lines)
            .SetValidator(new CreateOrderLineRequestValidator());
    }
}

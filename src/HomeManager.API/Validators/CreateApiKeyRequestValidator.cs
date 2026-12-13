using FluentValidation;
using HomeManager.API.Models.DTOs.Requests;
using HomeManager.Contracts.Pantry;

namespace HomeManager.API.Validators;

public class CreateApiKeyRequestValidator : AbstractValidator<CreateApiKeyRequest>
{
    private static readonly string[] s_validScopes = [PantryApi.ReadScope, PantryApi.WriteScope];

    public CreateApiKeyRequestValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Key name is required")
            .MaximumLength(100)
            .WithMessage("Key name cannot exceed 100 characters");

        RuleFor(x => x.Scopes)
            .NotEmpty()
            .WithMessage("At least one scope is required")
            .Must(scopes => scopes is null || scopes.All(s => s_validScopes.Contains(s)))
            .WithMessage($"Scopes must be '{PantryApi.ReadScope}' or '{PantryApi.WriteScope}'");

        RuleFor(x => x.ExpiresAt)
            .Must(expiresAt => expiresAt is null || expiresAt > timeProvider.GetUtcNow())
            .WithMessage("Expiry must be in the future");
    }
}

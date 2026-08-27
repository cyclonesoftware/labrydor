namespace Labrydor.Domain.Common;

internal static class Guard
{
    public static string NotBlank(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException($"{parameterName} must not be blank.");
        }

        return value.Trim();
    }

    public static Guid NotEmpty(Guid value, string parameterName)
    {
        if (value == Guid.Empty)
        {
            throw new DomainValidationException($"{parameterName} must not be empty.");
        }

        return value;
    }

    public static int Positive(int value, string parameterName)
    {
        if (value <= 0)
        {
            throw new DomainValidationException($"{parameterName} must be greater than zero.");
        }

        return value;
    }
}

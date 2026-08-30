using Labrydor.Application.Security;

namespace Labrydor.Application.Tests.Security;

public sealed class SecurityPrimitivesTests
{
    [Theory]
    [InlineData("secret://smtp-password", true, "smtp-password")]
    [InlineData("SECRET://Api", true, "Api")]
    [InlineData("  secret://x  ", true, "x")]
    [InlineData("plainvalue", false, null)]
    [InlineData("secret://", false, null)]
    public void SecretReferenceParsesSchemeOnly(string input, bool expected, string? expectedName)
    {
        bool parsed = SecretReference.TryParse(input, out SecretReference reference);
        Assert.Equal(expected, parsed);
        if (expected)
        {
            Assert.Equal(expectedName, reference.Name);
        }
    }

    [Fact]
    public void RedactorMasksAllKnownSecretsIncludingOverlaps()
    {
        SecretRedactor redactor = new(new[] { "pw123", "pw123456" });
        string text = "token=pw123456 and pw123";

        string redacted = redactor.Redact(text);

        Assert.DoesNotContain("pw123", redacted, StringComparison.Ordinal);
        Assert.Contains(SecretRedactor.Marker, redacted, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(LocalRole.Admin, LocalPermission.ManageSecrets, true)]
    [InlineData(LocalRole.Admin, LocalPermission.ManageCredentials, true)]
    [InlineData(LocalRole.Operator, LocalPermission.ManageConfiguration, true)]
    [InlineData(LocalRole.Operator, LocalPermission.ManageSecrets, false)]
    [InlineData(LocalRole.Auditor, LocalPermission.ViewAudit, true)]
    [InlineData(LocalRole.Auditor, LocalPermission.ManageConfiguration, false)]
    [InlineData(LocalRole.ReadOnly, LocalPermission.ViewHealth, true)]
    [InlineData(LocalRole.ReadOnly, LocalPermission.ExportDiagnostics, false)]
    public void AuthorizationPolicyGrantsExpectedPermissions(LocalRole role, LocalPermission permission, bool expected)
    {
        Assert.Equal(expected, LocalAuthorizationPolicy.IsAuthorized(role, permission));
    }

    [Fact]
    public void TokenHasherVerifiesMatchingTokenAndRejectsOthers()
    {
        Pbkdf2TokenHasher hasher = new();
        string salt = hasher.CreateSalt();
        string hash = hasher.Hash("correct-token", salt);

        Assert.True(hasher.Verify("correct-token", salt, hash));
        Assert.False(hasher.Verify("wrong-token", salt, hash));
    }
}

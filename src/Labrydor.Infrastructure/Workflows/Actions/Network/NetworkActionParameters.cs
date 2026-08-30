using Labrydor.Domain.Configuration;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>Parameter keys for the network-facing action executors.</summary>
public static class NetworkActionParameters
{
    // HTTP
    public const string Url = "url";
    public const string Method = "method";
    public const string Body = "body";
    public const string ContentType = "contentType";
    public const string AuthorizationSecret = "authorizationSecret";
    public const string HeaderPrefix = "header.";
    public const string AllowPrivateNetwork = "allowPrivateNetwork";
    public const string TimeoutSeconds = "timeoutSeconds";

    // Email
    public const string To = "to";
    public const string From = "from";
    public const string Subject = "subject";
    public const string SmtpHost = "smtpHost";
    public const string SmtpPort = "smtpPort";
    public const string SmtpUseSsl = "smtpUseSsl";
    public const string SmtpUsername = "smtpUsername";
    public const string SmtpPasswordSecret = "smtpPasswordSecret";

    // SFTP
    public const string SftpHost = "sftpHost";
    public const string SftpPort = "sftpPort";
    public const string SftpUsername = "sftpUsername";
    public const string SftpPasswordSecret = "sftpPasswordSecret";
    public const string Direction = "direction";
    public const string LocalPath = "localPath";
    public const string RemotePath = "remotePath";

    // Structured log
    public const string Level = "level";
    public const string Message = "message";

    // SNMP trap
    public const string SnmpHost = "host";
    public const string SnmpPort = "port";
    public const string SnmpVersion = "version";
    public const string SnmpCommunitySecret = "communitySecret";
    public const string SnmpUser = "user";
    public const string SnmpAuthSecret = "authSecret";
    public const string SnmpPrivSecret = "privSecret";
    public const string SnmpAuthProtocol = "authProtocol";
    public const string SnmpPrivProtocol = "privProtocol";
    public const string SnmpTrapOid = "trapOid";
    public const string SnmpError = "error";

    public static string? Get(WorkflowActionDefinition action, string key)
        => action.Parameters.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;

    public static bool GetBool(WorkflowActionDefinition action, string key, bool defaultValue)
        => bool.TryParse(Get(action, key), out bool value) ? value : defaultValue;

    public static int GetInt(WorkflowActionDefinition action, string key, int defaultValue)
        => int.TryParse(Get(action, key), out int value) && value > 0 ? value : defaultValue;
}

using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Workflows.Actions;
using Labrydor.Infrastructure.Workflows.Actions.Network;

namespace Labrydor.LocalApi.Console;

public enum ActionParameterInputKind
{
    Text = 1,
    Number = 2,
    Boolean = 3,
    SecretReference = 4,
    Multiline = 5
}

public sealed record ActionParameterField(
    string Name,
    string Label,
    ActionParameterInputKind InputKind,
    bool IsRequired = false,
    string? DefaultValue = null,
    bool IsRisky = false,
    string? HelpText = null,
    IReadOnlyList<string>? Choices = null);

public sealed record ActionKindSchema(
    WorkflowActionKind Kind,
    string DisplayName,
    string Description,
    IReadOnlyList<ActionParameterField> Parameters,
    bool RequiresDestructiveConfirmation = false);

public static class ActionParameterSchema
{
    public static IReadOnlyList<ActionKindSchema> All { get; } =
    [
        new(WorkflowActionKind.CopyFile, "Copy file", "Copies the triggering file to a destination directory.",
        [
            Text(FilesystemActionParameters.Source, "Source", defaultValue: "{event.path}"),
            Text(FilesystemActionParameters.DestinationDirectory, "Destination directory", required: true),
            Text(FilesystemActionParameters.DestinationFileName, "Destination file name"),
            Text(FilesystemActionParameters.Overwrite, "Overwrite policy", defaultValue: "Fail", risky: true, help: "Use Fail unless overwriting is intentional.")
        ]),
        new(WorkflowActionKind.MoveFile, "Move file", "Moves the triggering file to a destination directory.",
        [
            Text(FilesystemActionParameters.Source, "Source", defaultValue: "{event.path}"),
            Text(FilesystemActionParameters.DestinationDirectory, "Destination directory", required: true),
            Text(FilesystemActionParameters.DestinationFileName, "Destination file name"),
            Text(FilesystemActionParameters.Overwrite, "Overwrite policy", defaultValue: "Fail", risky: true)
        ]),
        new(WorkflowActionKind.RenameFile, "Rename file", "Renames the triggering file inside the watch root.",
        [
            Text(FilesystemActionParameters.Source, "Source", defaultValue: "{event.path}"),
            Text(FilesystemActionParameters.NewName, "New name", required: true),
            Text(FilesystemActionParameters.Overwrite, "Overwrite policy", defaultValue: "Fail", risky: true)
        ]),
        new(WorkflowActionKind.DeleteFile, "Delete file", "Deletes a file under the watch root.",
        [
            Text(FilesystemActionParameters.Path, "Path", defaultValue: "{event.path}", required: true)
        ], RequiresDestructiveConfirmation: true),
        new(WorkflowActionKind.CreateDirectory, "Create directory", "Creates a directory under the watch root.",
        [
            Text(FilesystemActionParameters.Path, "Path", required: true)
        ]),
        new(WorkflowActionKind.Zip, "Zip", "Creates an archive from a source directory.",
        [
            Text(FilesystemActionParameters.SourceDirectory, "Source directory", required: true),
            Text(FilesystemActionParameters.DestinationDirectory, "Destination directory", required: true),
            Text(FilesystemActionParameters.ArchiveName, "Archive name", required: true),
            Text(FilesystemActionParameters.Overwrite, "Overwrite policy", defaultValue: "Fail", risky: true)
        ]),
        new(WorkflowActionKind.ExtractZip, "Extract zip", "Extracts an archive into a destination directory.",
        [
            Text(FilesystemActionParameters.Source, "Archive path", required: true),
            Text(FilesystemActionParameters.DestinationDirectory, "Destination directory", required: true),
            Text(FilesystemActionParameters.Overwrite, "Overwrite policy", defaultValue: "Fail", risky: true)
        ]),
        new(WorkflowActionKind.ExecuteProcess, "Execute process", "Runs a specific executable.",
        [
            Text(ProcessActionParameters.Executable, "Executable", required: true),
            Text(ProcessActionParameters.WorkingDirectory, "Working directory"),
            Number(ProcessActionParameters.TimeoutSeconds, "Timeout seconds"),
            Number(ProcessActionParameters.OutputLimitChars, "Output limit", defaultValue: ProcessActionParameters.DefaultOutputLimitChars.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            Bool(ProcessActionParameters.AllowEventPathInterpolation, "Allow event path interpolation", risky: true, help: "Keep off unless arguments intentionally include event path placeholders.")
        ]),
        new(WorkflowActionKind.ExecutePowerShell, "PowerShell", "Runs a PowerShell script.",
        [
            Text(ProcessActionParameters.PowerShellExecutable, "PowerShell executable"),
            Multiline(ProcessActionParameters.Script, "Script", required: true),
            Text(ProcessActionParameters.WorkingDirectory, "Working directory"),
            Number(ProcessActionParameters.TimeoutSeconds, "Timeout seconds"),
            Bool(ProcessActionParameters.AllowEventPathInterpolation, "Allow event path interpolation", risky: true)
        ]),
        new(WorkflowActionKind.ExecuteCommand, "Command", "Runs a command shell command.",
        [
            Text(ProcessActionParameters.ShellExecutable, "Shell executable"),
            Multiline(ProcessActionParameters.Command, "Command", required: true),
            Text(ProcessActionParameters.WorkingDirectory, "Working directory"),
            Number(ProcessActionParameters.TimeoutSeconds, "Timeout seconds"),
            Bool(ProcessActionParameters.AllowEventPathInterpolation, "Allow event path interpolation", risky: true)
        ]),
        new(WorkflowActionKind.HttpRequest, "HTTP request", "Sends an outbound HTTP request.",
        [
            Text(NetworkActionParameters.Url, "URL", required: true),
            Choice(NetworkActionParameters.Method, "Method", "POST", ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"]),
            Multiline(NetworkActionParameters.Body, "Body"),
            Text(NetworkActionParameters.ContentType, "Content type"),
            Secret(NetworkActionParameters.AuthorizationSecret, "Authorization secret"),
            Bool(NetworkActionParameters.AllowPrivateNetwork, "Allow private network", risky: true, help: "Off by default to reduce SSRF risk."),
            Number(NetworkActionParameters.TimeoutSeconds, "Timeout seconds")
        ]),
        new(WorkflowActionKind.SftpTransfer, "SFTP transfer", "Uploads or downloads one file over SFTP.",
        [
            Text(NetworkActionParameters.SftpHost, "Host", required: true),
            Number(NetworkActionParameters.SftpPort, "Port", defaultValue: "22"),
            Text(NetworkActionParameters.SftpUsername, "Username", required: true),
            Secret(NetworkActionParameters.SftpPasswordSecret, "Password secret"),
            Choice(NetworkActionParameters.Direction, "Direction", "upload", ["upload", "download"]),
            Text(NetworkActionParameters.LocalPath, "Local path", required: true),
            Text(NetworkActionParameters.RemotePath, "Remote path", required: true)
        ]),
        new(WorkflowActionKind.SendEmail, "Send email", "Sends an SMTP email.",
        [
            Text(NetworkActionParameters.To, "To", required: true),
            Text(NetworkActionParameters.From, "From", required: true),
            Text(NetworkActionParameters.Subject, "Subject", required: true),
            Multiline(NetworkActionParameters.Body, "Message body"),
            Text(NetworkActionParameters.SmtpHost, "SMTP host", required: true),
            Number(NetworkActionParameters.SmtpPort, "SMTP port", defaultValue: "587"),
            Bool(NetworkActionParameters.SmtpUseSsl, "Use SSL"),
            Text(NetworkActionParameters.SmtpUsername, "SMTP username"),
            Secret(NetworkActionParameters.SmtpPasswordSecret, "SMTP password secret")
        ]),
        new(WorkflowActionKind.WriteStructuredLog, "Structured log", "Writes a structured log entry.",
        [
            Choice(NetworkActionParameters.Level, "Level", "Information", ["Trace", "Debug", "Information", "Warning", "Error", "Critical"]),
            Text(NetworkActionParameters.Message, "Message", required: true)
        ]),
        new(WorkflowActionKind.SendSnmpTrap, "SNMP trap", "Sends an SNMP trap.",
        [
            Text(NetworkActionParameters.SnmpHost, "Host", required: true),
            Number(NetworkActionParameters.SnmpPort, "Port", defaultValue: "162"),
            Choice(NetworkActionParameters.SnmpVersion, "Version", "v2c", ["v2c", "v3"]),
            Secret(NetworkActionParameters.SnmpCommunitySecret, "Community secret"),
            Text(NetworkActionParameters.SnmpUser, "User"),
            Secret(NetworkActionParameters.SnmpAuthSecret, "Auth secret"),
            Secret(NetworkActionParameters.SnmpPrivSecret, "Privacy secret"),
            Text(NetworkActionParameters.SnmpTrapOid, "Trap OID")
        ])
    ];

    public static ActionKindSchema For(WorkflowActionKind kind)
        => All.First(schema => schema.Kind == kind);

    private static ActionParameterField Text(
        string name,
        string label,
        bool required = false,
        string? defaultValue = null,
        bool risky = false,
        string? help = null)
        => new(name, label, ActionParameterInputKind.Text, required, defaultValue, risky, help,
            name == FilesystemActionParameters.Overwrite ? ["Fail", "Skip", "Overwrite"] : null);

    private static ActionParameterField Choice(string name, string label, string defaultValue, IReadOnlyList<string> choices)
        => new(name, label, ActionParameterInputKind.Text, DefaultValue: defaultValue, Choices: choices);

    private static ActionParameterField Number(string name, string label, string? defaultValue = null)
        => new(name, label, ActionParameterInputKind.Number, DefaultValue: defaultValue);

    private static ActionParameterField Bool(string name, string label, bool risky = false, string? help = null)
        => new(name, label, ActionParameterInputKind.Boolean, DefaultValue: "false", IsRisky: risky, HelpText: help);

    private static ActionParameterField Secret(string name, string label)
        => new(name, label, ActionParameterInputKind.SecretReference, HelpText: "Use a secret://name reference.");

    private static ActionParameterField Multiline(string name, string label, bool required = false)
        => new(name, label, ActionParameterInputKind.Multiline, required);
}

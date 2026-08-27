namespace Labrydor.Domain.Workflows;

public enum WorkflowActionKind
{
    CopyFile = 1,
    MoveFile = 2,
    RenameFile = 3,
    DeleteFile = 4,
    CreateDirectory = 5,
    ExecuteProcess = 6,
    ExecutePowerShell = 7,
    ExecuteCommand = 8,
    Zip = 9,
    ExtractZip = 10,
    HttpRequest = 11,
    SftpTransfer = 12,
    SendEmail = 13,
    WriteStructuredLog = 14,
    SendSnmpTrap = 15
}

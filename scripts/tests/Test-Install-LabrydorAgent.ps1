<#
.SYNOPSIS
    Exercises installer account selection without administrator rights or service/ACL changes.
#>
$ErrorActionPreference = 'Stop'

$installerPath = Join-Path $PSScriptRoot '..\Install-LabrydorAgent.ps1'
# All OS-mutating boundaries below are replaced; only the administrator requirement is removed.
$installer = [scriptblock]::Create(((Get-Content -LiteralPath $installerPath -Raw) -replace '(?m)^#requires -RunAsAdministrator\r?\n', ''))

function Assert-Equal($Actual, $Expected, $Message) {
    if ($Actual -ne $Expected) { throw "$Message (expected '$Expected', got '$Actual')" }
}

function Test-InstallCase([string] $Account, [string] $ReturnedUser, [bool] $Cancel = $false, [int] $RecoveryExitCode = 0) {
    $script:createdCredential = $null
    $script:aclIdentity = $null
    $script:aclGrants = @()
    $script:aclProtected = $false
    $script:promptCount = 0
    $script:providedCredential = if ($Cancel) { $null } else {
        [pscredential]::new($ReturnedUser, (ConvertTo-SecureString 'test-only-password' -AsPlainText -Force))
    }
    $script:recoveryExitCode = $RecoveryExitCode

    function Test-Path { param($LiteralPath) return $true }
    function Get-Service { param($Name, $ErrorAction) return $null }
    function New-Item { param($ItemType, $Path, [switch]$Force) }
    function Get-Credential { param($UserName, $Message) $script:promptCount++; return $script:providedCredential }
    function New-Service {
        param($Name, $BinaryPathName, $DisplayName, $Description, $StartupType, $Credential)
        $script:createdCredential = $Credential
        Assert-Equal $Name 'LabrydorAgent' 'Service name changed'
        Assert-Equal $BinaryPathName '"C:\Installer Test\Labrydor.Agent.exe"' 'Binary path must remain quoted'
        Assert-Equal $StartupType 'Automatic' 'Startup policy changed'
    }
    function sc.exe { $global:LASTEXITCODE = $script:recoveryExitCode }
    function Get-Acl {
        param($LiteralPath)
        $acl = [pscustomobject]@{}
        $acl | Add-Member -MemberType ScriptMethod -Name AddAccessRule -Value {
            param($rule)
            $script:aclIdentity = $rule.IdentityReference.Value
            $script:aclGrants += $rule.IdentityReference.Value
            if (($rule.FileSystemRights -band [System.Security.AccessControl.FileSystemRights]::Modify) -eq 0) {
                throw 'Data directory requires Modify access'
            }
        }
        $acl | Add-Member -MemberType ScriptMethod -Name SetAccessRuleProtection -Value {
            param($isProtected, $preserveInheritance)
            $script:aclProtected = $isProtected -and -not $preserveInheritance
        }
        return $acl
    }
    function Set-Acl { param($LiteralPath, $AclObject) }
    function Write-Host { param($Object) }

    $arguments = @{ BinaryPath = 'C:\Installer Test\Labrydor.Agent.exe'; DataDirectory = 'C:\Installer Test\Data' }
    if ($Account) { $arguments.Account = $Account }
    & $installer @arguments
}

Test-InstallCase -ReturnedUser 'unused'
Assert-Equal $script:createdCredential.UserName 'NT SERVICE\LabrydorAgent' 'Default service identity must be least-privileged'
Assert-Equal $script:createdCredential.Password.Length 0 'Virtual accounts must not prompt for or carry a password'
Assert-Equal $script:aclIdentity 'NT SERVICE\LabrydorAgent' 'ACL identity must match service identity'
Assert-Equal $script:promptCount 0 'Default installation must not prompt'
Assert-Equal $script:aclProtected $true 'Data directory must not inherit ProgramData access for Users'
Assert-Equal ($script:aclGrants -join ',') 'S-1-5-18,S-1-5-32-544,NT SERVICE\LabrydorAgent' 'Only SYSTEM, Administrators, and the service may access data'

Test-InstallCase -Account 'DOMAIN\requested' -ReturnedUser 'DOMAIN\selected'
Assert-Equal $script:createdCredential.UserName 'DOMAIN\selected' 'Explicit credential must be used'
Assert-Equal $script:aclIdentity 'DOMAIN\selected' 'ACL must match the identity returned by the credential prompt'
Assert-Equal $script:promptCount 1 'Explicit account must prompt once'

$cancelled = $false
try { Test-InstallCase -Account 'DOMAIN\requested' -ReturnedUser 'unused' -Cancel $true }
catch { if ($_.Exception.Message -notlike '*installation was cancelled*') { throw }; $cancelled = $true }
Assert-Equal $cancelled $true 'Cancelled prompt must fail installation'
Assert-Equal ($null -eq $script:createdCredential) $true 'Cancelled prompt must not register a service'

$recoveryFailed = $false
try { Test-InstallCase -ReturnedUser 'unused' -RecoveryExitCode 5 }
catch { if ($_.Exception.Message -notlike '*Failed to configure service recovery*') { throw }; $recoveryFailed = $true }
Assert-Equal $recoveryFailed $true 'Native recovery command failure must propagate'
# The mocked sc.exe failure leaves a non-zero exit code that CI shells would report as a failed step.
$global:LASTEXITCODE = 0
Write-Host 'Passed: default identity, explicit identity/ACL, cancelled credentials, recovery failure.'

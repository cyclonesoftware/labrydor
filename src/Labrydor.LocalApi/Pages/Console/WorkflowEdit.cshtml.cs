using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Labrydor.Application.Configuration;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Labrydor.Application.Workflows;
using Labrydor.Domain.Configuration;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class WorkflowEditModel : ConsolePageModel
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly LocalConfigurationService _configuration;
    private readonly WorkflowPreviewService _preview;
    private readonly LocalSecretService _secrets;
    private readonly IDataProtector _reviewProtection;

    public WorkflowEditModel(LocalRequestAuthorizer authorizer, LocalConfigurationService configuration,
        WorkflowPreviewService preview, LocalSecretService secrets, IDataProtectionProvider protection) : base(authorizer)
    {
        _configuration = configuration;
        _preview = preview;
        _secrets = secrets;
        _reviewProtection = protection.CreateProtector("Labrydor.WorkflowReview.v1");
    }

    [BindProperty(SupportsGet = true)] public Guid? Id { get; set; }
    [BindProperty] public string EditorJson { get; set; } = string.Empty;
    [BindProperty] public string? ReviewToken { get; set; }
    [BindProperty] public string? SampleFile { get; set; }
    [BindProperty] public bool ConfirmRealEffects { get; set; }
    [BindProperty] public bool ConfirmActivation { get; set; }
    public string BootstrapJson { get; private set; } = "{}";
    public string Heading => Id.HasValue ? "Edit workflow" : "Create a workflow";

    public async Task<IActionResult> OnGetAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewConfiguration);
        if (failure is not null) { return failure; }
        EffectiveConfiguration current = await _configuration.GetEffectiveAsync(HttpContext.RequestAborted);
        WorkflowEditorDocument document = new() { ExpectedVersion = current.Version?.Value };
        if (Id is { } id)
        {
            WorkflowDefinition? workflow = current.Workflows.FirstOrDefault(item => item.Id.Value == id);
            if (workflow is null) { return NotFound(); }
            document = WorkflowEditorBuilder.FromWorkflow(workflow, current.Version?.Value);
        }
        bool canManage = LocalAuthorizationPolicy.IsAuthorized(Principal!.Role, LocalPermission.ManageConfiguration);
        bool canManageSecrets = LocalAuthorizationPolicy.IsAuthorized(Principal.Role, LocalPermission.ManageSecrets);
        IReadOnlyList<string> secrets = canManageSecrets ? await _secrets.ListNamesAsync(HttpContext.RequestAborted) : [];
        BootstrapJson = JsonSerializer.Serialize(new
        {
            document, schemas = ActionParameterSchema.All, secrets, canManage, canManageSecrets,
            draftKey = $"labrydor-workflow:{Request.Host}:{Actor}:{Id?.ToString() ?? "new"}",
            watches = current.Watches.Select(watch => new
            {
                id = watch.Id.Value, watch.Name, watch.RootPath, events = watch.EventKinds.Select(kind => kind.ToString()),
                workflowName = current.Workflows.FirstOrDefault(workflow => workflow.Id == watch.WorkflowId)?.Name,
                filterCount = watch.Filters.Count, local = watch.Ownership == ConfigurationObjectOwnership.LocalOwned
            }),
            attached = current.Watches.Where(watch => Id.HasValue && watch.WorkflowId?.Value == Id).Select(watch => watch.Name)
        }, JsonOptions);
        return Page();
    }

    public Task<IActionResult> OnPostAsync() => OnPostValidateAsync();
    public Task<IActionResult> OnPostValidateAsync() => ProcessAsync("validate");
    public Task<IActionResult> OnPostActivateAsync() => ProcessAsync("activate");
    public Task<IActionResult> OnPostTestRunAsync() => ProcessAsync("test");

    private async Task<IActionResult> ProcessAsync(string operation)
    {
        IActionResult? failure = Require(LocalPermission.ManageConfiguration);
        if (failure is not null) { return failure; }
        if (string.IsNullOrWhiteSpace(EditorJson) || EditorJson.Length > 262144)
        {
            return Error("configuration", "The draft is empty or too large.");
        }
        try
        {
            WorkflowEditorDocument? document = JsonSerializer.Deserialize<WorkflowEditorDocument>(EditorJson, JsonOptions);
            if (document is null) { return Error("configuration", "The draft could not be read."); }
            EffectiveConfiguration current = await _configuration.GetEffectiveAsync(HttpContext.RequestAborted);
            WorkflowEditorBuild built = WorkflowEditorBuilder.Build(document, current);
            if (built.Errors.Count > 0) { return new JsonResult(new { ok = false, errors = built.Errors }); }
            ConfigurationValidationResult validation = _configuration.Validate(built.Package!);
            if (!validation.IsValid) { return Error("configuration", ConsoleConfigurationEditor.DescribeValidation(validation)); }
            if (operation == "activate")
            {
                if (!ConfirmActivation || !ReviewMatches()) { return Error("review", "Validate and review these exact changes, then confirm activation."); }
                ConfigurationApplyResult applied = await _configuration.ApplyChangesAsync(built.Package!,
                    document.ExpectedVersion is { } version ? new ConfigurationVersion(version) : null, Actor, HttpContext.RequestAborted);
                return applied.Succeeded
                    ? new JsonResult(new { ok = true, redirect = $"/console/workflows?activated={document.Id}" })
                    : Error("configuration", applied.FailureReason ?? ConsoleConfigurationEditor.DescribeValidation(applied.Validation));
            }
            string token = _reviewProtection.Protect(ReviewFingerprint());
            if (operation == "test")
            {
                if (!ConfirmRealEffects || !ReviewMatches()) { return Error("test", "Validate first and confirm that this test will execute real actions."); }
                if (built.TestWatch is null) { return Error("test", "Choose a folder trigger before testing this workflow."); }
                if (string.IsNullOrWhiteSpace(SampleFile) || !Path.IsPathFullyQualified(SampleFile)) { return Error("test", "Enter the full path to a sample file on this Agent."); }
                string root = Path.GetFullPath(built.TestWatch.RootPath);
                string sample = Path.GetFullPath(SampleFile);
                string relative = Path.GetRelativePath(root, sample);
                if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                {
                    return Error("test", "The sample file must be inside the selected watch folder.");
                }
                if (!System.IO.File.Exists(sample)) { return Error("test", "The sample file is missing or inaccessible to this Agent."); }
                WorkflowPreviewResult result = await _preview.RunOnceAsync(built.Workflow!, built.TestWatch, sample, HttpContext.RequestAborted);
                // Executor messages may contain external response bodies. Render result codes only here.
                return new JsonResult(new { ok = true, reviewToken = token, succeeded = result.Succeeded,
                    steps = result.Steps.Select(step => new { name = step.ActionName, outcome = step.Outcome.ToString(), code = step.ResultCode }),
                    impact = built.Impact });
            }
            return new JsonResult(new { ok = true, reviewToken = token, impact = built.Impact,
                canTest = built.TestWatch is not null, folderExists = built.TestWatch is not null && Directory.Exists(built.TestWatch.RootPath) });
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or FormatException or NotSupportedException)
        {
            return Error("configuration", "Some draft fields are invalid. Check the action types, paths, and field values.");
        }
    }

    private string ReviewFingerprint()
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Actor}\n{EditorJson}")));

    private bool ReviewMatches()
    {
        if (string.IsNullOrEmpty(ReviewToken)) { return false; }
        try { return _reviewProtection.Unprotect(ReviewToken) == ReviewFingerprint(); }
        catch (CryptographicException) { return false; }
    }

    private static JsonResult Error(string field, string message)
        => new(new { ok = false, errors = new Dictionary<string, string> { [field] = message } });
}

using Labrydor.Application.LocalControl;
using Labrydor.Application.Persistence;
using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class AuditModel : ConsolePageModel
{
    private readonly LocalHistoryService _history;

    public AuditModel(LocalRequestAuthorizer authorizer, LocalHistoryService history)
        : base(authorizer)
    {
        _history = history ?? throw new ArgumentNullException(nameof(history));
    }

    public IReadOnlyList<AuditEvent> Audit { get; private set; } = Array.Empty<AuditEvent>();

    public async Task<IActionResult> OnGetAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewAudit);
        if (failure is not null)
        {
            return failure;
        }

        Audit = await _history.GetRecentAuditAsync(100, HttpContext.RequestAborted).ConfigureAwait(false);
        return Page();
    }
}

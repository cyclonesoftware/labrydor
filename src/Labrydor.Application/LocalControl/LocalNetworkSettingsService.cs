using Labrydor.Application.Security;
using Labrydor.Application.Time;

namespace Labrydor.Application.LocalControl;

public sealed record LocalNetworkBindingSettings(
    bool BindWebUiAllInterfaces,
    bool BindApiAllInterfaces,
    int ListenPort = 5075);

public interface ILocalNetworkSettingsStore
{
    Task<LocalNetworkBindingSettings> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(LocalNetworkBindingSettings settings, DateTimeOffset updatedAtUtc, CancellationToken cancellationToken);
}

public sealed class LocalNetworkSettingsService
{
    private readonly ILocalNetworkSettingsStore _store;
    private readonly ILocalAuditWriter _audit;
    private readonly IClock _clock;
    private volatile LocalNetworkBindingSettings _current = new(false, false, 5075);
    private bool _loaded;

    public LocalNetworkSettingsService(
        ILocalNetworkSettingsStore store,
        ILocalAuditWriter audit,
        IClock clock)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public LocalNetworkBindingSettings Current => _current;

    public async Task<LocalNetworkBindingSettings> GetAsync(CancellationToken cancellationToken)
    {
        if (!_loaded)
        {
            _current = await _store.GetAsync(cancellationToken).ConfigureAwait(false);
            _loaded = true;
        }

        return _current;
    }

    public async Task SaveAsync(
        LocalNetworkBindingSettings settings,
        string actor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.ListenPort is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "Listen port must be between 1 and 65535.");
        }

        LocalNetworkBindingSettings previous = await GetAsync(cancellationToken).ConfigureAwait(false);
        DateTimeOffset now = _clock.UtcNow;
        await _store.SaveAsync(settings, now, cancellationToken).ConfigureAwait(false);
        _current = settings;
        _loaded = true;

        await _audit.RecordAsync(
            actor,
            "network_binding_updated",
            "local_network_settings",
            $"ui={previous.BindWebUiAllInterfaces},api={previous.BindApiAllInterfaces},port={previous.ListenPort}",
            $"ui={settings.BindWebUiAllInterfaces},api={settings.BindApiAllInterfaces},port={settings.ListenPort}",
            cancellationToken).ConfigureAwait(false);
    }
}

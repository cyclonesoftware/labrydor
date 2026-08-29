using System.Text.Json;

namespace Labrydor.Platform.Windows.Monitoring.Usn;

internal static class UsnJournalCheckpointSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static string Serialize(UsnJournalCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        return JsonSerializer.Serialize(checkpoint, JsonOptions);
    }

    internal static bool TryDeserialize(string value, out UsnJournalCheckpoint? checkpoint)
    {
        checkpoint = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            checkpoint = JsonSerializer.Deserialize<UsnJournalCheckpoint>(value, JsonOptions);
            return checkpoint is { FormatVersion: UsnJournalCheckpoint.CurrentFormatVersion };
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

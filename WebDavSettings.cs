using System.Text.Json.Serialization;

namespace DeskNote;

internal sealed class WebDavSettings
{
    public bool Enabled { get; set; }

    public bool AutoSync { get; set; } = true;

    public string Url { get; set; } = string.Empty;

    public string UserName { get; set; } = string.Empty;

    public string PasswordProtected { get; set; } = string.Empty;

    public string LastSyncedHash { get; set; } = string.Empty;

    public string LastSyncIdentity { get; set; } = string.Empty;

    public DateTimeOffset? LastSyncedAt { get; set; }

    [JsonIgnore]
    public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(Url);

    public WebDavSettings Clone() => (WebDavSettings)MemberwiseClone();

    public void ResetSyncState()
    {
        LastSyncedHash = string.Empty;
        LastSyncIdentity = string.Empty;
        LastSyncedAt = null;
    }
}

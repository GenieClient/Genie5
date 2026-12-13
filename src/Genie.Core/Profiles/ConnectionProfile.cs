using Genie.Core.Connection;

namespace Genie.Core.Profiles;

public sealed class ConnectionProfile
{
    public Guid   Id              { get; set; } = Guid.NewGuid();
    public string Name            { get; set; } = string.Empty;
    public bool   IsSimutronics   { get; set; } = true;
    public string GameCode        { get; set; } = "DR";
    public string CharacterName   { get; set; } = string.Empty;
    public string AccountName     { get; set; } = string.Empty;
    public string Host            { get; set; } = string.Empty;
    public int    Port            { get; set; } = 4000;
    public bool   AutoConnect     { get; set; }

    /// <summary>
    /// How this profile reaches the game. <see cref="ConnectionMode.DirectSGE"/>
    /// (default) authenticates via eaccess.play.net using the account/password
    /// fields; <see cref="ConnectionMode.LichHeadless"/> ignores credentials and
    /// connects straight to <see cref="Host"/>:<see cref="Port"/> where a
    /// headless Lich 5 (detachable client) has already authenticated;
    /// <see cref="ConnectionMode.LichProxy"/> logs in with the account/password
    /// fields like DirectSGE and sends the game key to a Lich started with
    /// <c>--genie</c> and the instance flags (Genie 4's <c>#lc</c>). Serialized as a
    /// number; older profiles without the field deserialize to DirectSGE (0).
    /// </summary>
    public ConnectionMode Mode    { get; set; } = ConnectionMode.DirectSGE;
    // AES-GCM encrypted, base64: nonce(12) + tag(16) + ciphertext
    public string EncryptedPassword { get; set; } = string.Empty;

    /// <summary>
    /// FE handshake identifier this profile should use. Defaults to
    /// <c>GENIE</c> (Genie 4 parity). Setting to <c>STORM</c> may cause DR
    /// to send richer click markup for usage help / news / directions.
    /// Stored per-profile so a user with multiple characters can flip
    /// independently.
    /// </summary>
    public string FrontEndId      { get; set; } = "GENIE";

    /// <summary>
    /// Name of the layout preset to auto-apply when this profile connects —
    /// settable from the Connect dialog's Layout picker or the Layout menu.
    /// Resolved against the profile's own layout store first, then the global
    /// store; empty means keep the current layout (then the global default
    /// rules apply, else the built-in layout).
    /// </summary>
    public string DefaultLayoutName { get; set; } = string.Empty;

    /// <summary>
    /// Optional per-profile data root. When set, this profile's data (its
    /// Config / Scripts / Maps / Plugins / Logs / Layouts) lives under this
    /// folder instead of the default location (per-user AppData, or beside the
    /// exe in portable mode). Lets a user keep one character on a synced drive
    /// or USB stick and another local. Empty = use the default root.
    /// <para>
    /// The master profile list (<c>profiles.json</c>) and global app settings
    /// always stay in the default root — they have to, since that's where the
    /// app reads this override from in the first place.
    /// </para>
    /// </summary>
    public string DataDirectory { get; set; } = string.Empty;

    /// <summary>
    /// Disambiguated label for profile pickers: the user's profile <see cref="Name"/>
    /// plus the <c>Character-Account</c> identity, so two same-named characters on
    /// different accounts are distinguishable in the dropdown. Falls back to just
    /// the identity (or "(unnamed)") when there's no Name. (Pre-publish #4.)
    /// </summary>
    public string PickerLabel
    {
        get
        {
            var id = CharacterIdentity.Format(CharacterName, AccountName);
            if (string.IsNullOrWhiteSpace(Name))
                return id.Length > 0 ? id : "(unnamed)";
            return id.Length > 0 && !string.Equals(Name, id, System.StringComparison.OrdinalIgnoreCase)
                ? $"{Name}  —  {id}"
                : Name;
        }
    }
}

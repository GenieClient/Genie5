using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Genie.Core.Connection;

namespace Genie.Core.Profiles;

/// <summary>
/// The saved connection profiles, in one file shared by every running copy of
/// the app. Each copy holds the list in memory, so <see cref="Save"/> merges
/// with the file instead of overwriting it.
/// </summary>
public sealed class ProfileStore
{
    private readonly JsonSerializerOptions _json = new() { WriteIndented = true };
    private readonly List<ConnectionProfile> _profiles = new();

    // Each profile as the file had it when this store last read or wrote it.
    // A field that differs from it now was changed here.
    private readonly Dictionary<Guid, JsonObject> _baseline = new();

    // Profiles another copy deleted while this one was connected on them. Each
    // stays in the list until the connection ends and is not written meanwhile.
    private readonly HashSet<Guid> _held = new();

    // Profiles whose Auto-connect this store turned off because another was
    // turned on here, each with the Id of that one. If it turns out to be held
    // or gone, it is not written, so the flags it cleared go back to what the
    // file has (public #533).
    private readonly Dictionary<Guid, Guid> _autoConnectClearedFor = new();

    private static readonly PropertyInfo[] _settable = typeof(ConnectionProfile)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanRead && p.CanWrite)
        .ToArray();

    public IReadOnlyList<ConnectionProfile> Profiles => _profiles;

    /// <summary>Set when the last <see cref="Load"/> could not read the file:
    /// the reason, plus the path the unreadable original was quarantined to.
    /// Null after a clean load (including "no file yet"). The host surfaces
    /// this — starting with zero profiles when the user had ten must never be
    /// silent, or it reads as the app having eaten their accounts.</summary>
    public string? LastLoadError { get; private set; }

    /// <summary>Why the last <see cref="Save"/> returned false. Null after a
    /// save that went through.</summary>
    public string? LastSaveError { get; private set; }

    /// <summary>Read the profile list, tolerating a damaged file.
    ///
    /// <para>This was the only config loader in the app with no error handling,
    /// and it runs from the MainWindowViewModel constructor by way of
    /// <c>App.OnFrameworkInitializationCompleted</c> — an <c>async void</c>
    /// framework override, where a JsonException is unhandled and the process
    /// exits. One torn write meant the app could never start again until the
    /// user found and hand-deleted profiles.json, which also destroyed every
    /// saved account and encrypted password (2026-08-31 stability review).</para>
    ///
    /// <para>A damaged file is moved aside rather than deleted, so the bytes
    /// holding those encrypted passwords survive for hand-recovery — the next
    /// <see cref="Save"/> would otherwise overwrite them for good.</para>
    /// </summary>
    public void Load(string path)
    {
        _profiles.Clear();
        _baseline.Clear();
        _held.Clear();
        _autoConnectClearedFor.Clear();
        LastLoadError = null;
        // Another running copy may be in the middle of a save. On Windows the
        // file cannot be opened while it is swapped in, and for a moment may
        // not be there at all; read then, it would look unreadable or missing
        // and this copy would start with no profiles. So wait for the save.
        // If the lock is still held after the wait, read anyway: starting
        // matters more, and the read below retries.
        TryLock(path, out var readLock);
        try { LoadLocked(path); }
        finally { Unlock(readLock); }
    }

    private void LoadLocked(string path)
    {
        if (!File.Exists(path)) return;

        // A file written before the owner-only rule (dev #56) may be group- or
        // world-readable; tighten it now rather than waiting for the next Save,
        // which only happens when the user edits a profile.
        RestrictToOwner(path);

        try
        {
            var loaded = JsonSerializer.Deserialize<List<ConnectionProfile>>(
                ReadText(path), _json) ?? new();
            _profiles.AddRange(loaded);
            RememberBaseline();
        }
        catch (Exception ex)
        {
            // Anything the file can throw is the same story: unreadable, and
            // starting is more important than reading it. Includes IO errors,
            // not just malformed JSON — a locked or unreadable file must not
            // block startup either.
            _profiles.Clear();   // a partial AddRange before the throw would be worse than none
            _baseline.Clear();   // or a later save would take what is left in it as removed here
            var quarantine = path + ".corrupt";
            try
            {
                File.Copy(path, quarantine, overwrite: true);
                RestrictToOwner(quarantine);   // it holds the same encrypted passwords
                LastLoadError = $"{ex.Message} (unreadable copy kept at {quarantine})";
            }
            catch
            {
                // Could not even copy it. Say so rather than implying a backup exists.
                LastLoadError = $"{ex.Message} (the original could not be copied aside)";
            }
        }
    }

    /// <summary>Write the profile list atomically. Returns false on failure
    /// instead of throwing — callers run from UI handlers. Also false, with
    /// nothing written, while another running copy is saving: the changes
    /// made here are kept and go with the next Save.
    ///
    /// <para>The file is read again first and only this store's own changes go
    /// on top of it (<see cref="MergeWith"/>). Another running copy of the app
    /// may have written the file since; writing the list as held here would
    /// undo that, and drop a profile it added along with its saved password.</para>
    ///
    /// <para><paramref name="inUse"/> is the profile this copy is connected
    /// on, null when it is not connected. When another copy has deleted that
    /// profile it stays in the list here, because the session still uses it,
    /// but the deletion stands: the profile is not written to the file and
    /// stays on the deleted list, whatever this copy changed on it. It goes
    /// from the list at the first save or refresh that no longer names it as
    /// in use.</para>
    ///
    /// <para>The deleted list beside the file is brought up to date before the
    /// profiles are written. When that write fails the list is put back, which
    /// can itself fail.</para>
    ///
    /// <para>Writes a sibling temp file and swaps it in, so an interrupted write
    /// (crash, power loss, full disk) leaves the previous good file untouched
    /// rather than a half-serialized one. Same idiom as the analytics rollup.</para>
    ///
    /// <para>On Linux and macOS the file is owner-only (0600): it holds the
    /// encrypted passwords, and a plain write would take the process umask and
    /// usually come out world-readable (dev #56). The temp file is CREATED with
    /// that mode, so the secrets are never on disk under a wider one, and the
    /// swap is a rename, which keeps the temp file's mode. On Windows the
    /// per-user profile ACL already does this job.</para>
    /// </summary>
    public bool Save(string path, Guid? inUse = null)
    {
        var tmp = path + ".tmp";
        LastSaveError = null;
        // Two copies saving at the same moment would both read, then both
        // write. The lock makes the second wait for the first.
        if (!TryLock(path, out var saveLock))
        {
            // Writing beside a save that is under way could undo its changes,
            // or have this one undone and its temp file taken.
            LastSaveError = "another running copy of the app was saving the profile list";
            return false;
        }
        HashSet<Guid>? deleted = null;
        var listChanged = false;
        try
        {
            deleted = ReadDeleted(path);
            // In the baseline and gone from the list: removed here.
            var removedHere = _baseline.Keys.Where(id => _profiles.All(p => p.Id != id)).ToList();

            if (File.Exists(path))
            {
                if (ReadEntries(path) is { } onDisk)
                {
                    // Moved now, not after the write: if the write fails, what
                    // the file gave must not read as changed here next time.
                    if (MergeWith(onDisk, deleted, inUse)) RememberBaseline(onDisk);
                }
                // Unreadable, so nothing to merge with. Keep its bytes, as Load does.
                else try { File.Copy(path, path + ".corrupt", overwrite: true); RestrictToOwner(path + ".corrupt"); } catch { /* best effort */ }
            }

            // A profile held for the connection is in the list and not in the
            // file: writing it would undo the deletion in the other copy.
            var written = _profiles.Where(p => !(_held.Contains(p.Id) && deleted.Contains(p.Id))).ToList();

            // The list first: a deletion is on it before the profile leaves
            // the file. A profile about to be written is not a deleted one.
            var nowDeleted = deleted.Union(removedHere).Except(written.Select(p => p.Id)).ToHashSet();
            if (!nowDeleted.SetEquals(deleted)) { WriteDeleted(path, nowDeleted); listChanged = true; }

            // A temp left by a crashed run could carry a wider mode, and the
            // create mode below only applies to a file that does not exist yet.
            if (File.Exists(tmp)) File.Delete(tmp);

            var options = new FileStreamOptions
            {
                Mode   = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share  = FileShare.None,
            };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = OwnerOnly;   // throws on Windows, hence the gate

            using (var stream = new FileStream(tmp, options))
            using (var writer = new StreamWriter(stream))
                writer.Write(JsonSerializer.Serialize(written, _json));

            // Retried: on Windows the swap fails while anything else has the
            // file open, such as a virus scanner or an older build reading it.
            WhenNotInUse(() =>
            {
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else                   File.Move(tmp, path);
                return true;
            });
            // A held profile was not written, so it keeps the entry it had:
            // what the file last held of it.
            var heldEntries = _profiles.Where(p => !written.Contains(p) && _baseline.ContainsKey(p.Id))
                                       .ToDictionary(p => p.Id, p => _baseline[p.Id]);
            RememberBaseline();
            foreach (var (id, entry) in heldEntries) _baseline[id] = entry;
            _autoConnectClearedFor.Clear();   // what they were cleared for is written now
            return true;
        }
        catch (Exception ex)
        {
            LastSaveError = ex.Message;
            // Never leave the temp behind to be mistaken for real state.
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best effort */ }
            // The profiles were not written, so the list goes back as it was.
            if (listChanged) try { WriteDeleted(path, deleted!); } catch { /* best effort */ }
            try { File.Delete(DeletedPath(path) + ".tmp"); } catch { /* best effort */ }
            return false;
        }
        finally { Unlock(saveLock); }
    }

    /// <summary>Take in what other running copies have written since this store
    /// last read the file, keeping anything changed here and not yet saved.
    /// Writes nothing. Call it before showing the list. A missing or unreadable
    /// file changes nothing. <paramref name="inUse"/> is as for
    /// <see cref="Save"/>.</summary>
    public void Refresh(string path, Guid? inUse = null)
    {
        // Not in the middle of another copy's save, as for Load. Without the
        // lock after the wait, the list stays as it is until the next refresh.
        if (!TryLock(path, out var readLock)) return;
        try
        {
            if (!File.Exists(path) || ReadEntries(path) is not { } onDisk) return;
            // The file is the baseline now; an unsaved change made here still
            // differs from it, so the next Save carries it.
            if (MergeWith(onDisk, ReadDeleted(path), inUse)) RememberBaseline(onDisk);
        }
        catch { /* an old list is better than none */ }
        finally { Unlock(readLock); }
    }

    /// <summary>
    /// Fold the file's profiles into the list in memory, matching by Id:
    /// <list type="bullet">
    /// <item>in both: a field changed here keeps this store's value, any other
    /// takes the file's;</item>
    /// <item>only in the file: another copy added it, so it comes in, unless it
    /// was removed here;</item>
    /// <item>only in memory: added here, so it stays. One the file used to have
    /// stays too and is written back, because a build from before the merge
    /// writes its whole list and drops what it never read. One on the
    /// <paramref name="deleted"/> list goes, unless it was changed here. The
    /// one <paramref name="inUse"/> is held instead: it stays, is not written
    /// by <see cref="Save"/>, and goes once it is no longer in use, changed or
    /// not.</item>
    /// </list>
    /// Profiles already in memory are updated in place, because the connected
    /// profile and open dialogs hold on to them. The list takes the file's
    /// order, with profiles added here last. Returns false and changes nothing
    /// when Ids are missing or repeated, so profiles cannot be matched.
    /// </summary>
    private bool MergeWith(List<FileEntry> onDisk, HashSet<Guid> deleted, Guid? inUse)
    {
        if (onDisk.Any(e => e.Id is null)
            || onDisk.Select(e => e.Id).Distinct().Count() != onDisk.Count
            || _profiles.Select(p => p.Id).Distinct().Count() != _profiles.Count)
            return false;

        // Auto-connect turned on here and not saved yet.
        var autoConnectHere = _profiles.FirstOrDefault(p => p.AutoConnect
            && !(_baseline.TryGetValue(p.Id, out var was)
                 && was[nameof(ConnectionProfile.AutoConnect)]?.GetValue<bool>() == true))?.Id;

        var inMemory = _profiles.ToDictionary(p => p.Id);
        var merged   = new List<ConnectionProfile>();

        foreach (var e in onDisk)
        {
            var id = e.Id!.Value;
            _baseline.TryGetValue(id, out var before);
            if (!inMemory.TryGetValue(id, out var profile))
            {
                if (before is null) merged.Add(e.Profile);   // added by another copy
                continue;                                     // else removed here
            }

            if (before is not null)
            {
                var combined = (JsonObject)e.Raw.DeepClone();
                foreach (var (field, mine) in ToEntry(profile))
                    if (!JsonNode.DeepEquals(mine, before[field]))
                        combined[field] = mine?.DeepClone();
                if (combined.Deserialize<ConnectionProfile>(_json) is { } result)
                    foreach (var p in _settable) p.SetValue(profile, p.GetValue(result));
            }
            merged.Add(profile);
        }

        var onDiskIds = onDisk.Select(e => e.Id!.Value).ToHashSet();
        _held.ExceptWith(onDiskIds);        // written again since, so a profile like any other
        foreach (var profile in _profiles)
        {
            if (onDiskIds.Contains(profile.Id)) continue;
            if (!deleted.Contains(profile.Id))
            {
                _held.Remove(profile.Id);
                merged.Add(profile);        // added here, or dropped by an older build
            }
            else if (profile.Id == inUse)
            {
                _held.Add(profile.Id);      // deleted in another copy; kept for the connection
                merged.Add(profile);
            }
            else if (_held.Remove(profile.Id)
                     || (_baseline.TryGetValue(profile.Id, out var before)
                         && JsonNode.DeepEquals(ToEntry(profile), before)))
                _baseline.Remove(profile.Id);   // deleted in another copy
            else
                merged.Add(profile);        // deleted in another copy, but changed here
        }

        _profiles.Clear();
        _profiles.AddRange(merged);

        // Auto-connect belongs to one profile. Turning it on here cleared the
        // others this copy held; one another copy turned on since has come in
        // from the file and is cleared now. Not for a profile that is held or
        // has just gone: it is not written, and the file would be left with none.
        if (autoConnectHere is { } on && !_held.Contains(on) && _profiles.Any(p => p.Id == on))
        {
            foreach (var profile in _profiles)
                if (profile.Id != on) profile.AutoConnect = false;
        }
        else if (autoConnectHere is { } notWritten)
        {
            // The one turned on is held or gone, so it is not written. The
            // others it cleared take the file's flag again, or the file would
            // be left with no auto-connect profile at all (public #533).
            var onFile = onDisk.ToDictionary(e => e.Id!.Value, e => e.Profile.AutoConnect);
            foreach (var (other, by) in _autoConnectClearedFor.ToList())
            {
                if (by != notWritten) continue;
                if (onFile.TryGetValue(other, out var flag) && _profiles.FirstOrDefault(p => p.Id == other) is { } cleared)
                    cleared.AutoConnect = flag;
                _autoConnectClearedFor.Remove(other);
            }
        }
        return true;
    }

    /// <summary>One profile as read from the file. <c>Id</c> is null when the
    /// entry carries none (a hand-written file).</summary>
    private sealed record FileEntry(Guid? Id, JsonObject Raw, ConnectionProfile Profile);

    /// <summary>The file's profiles, or null when it cannot be read as a profile
    /// list.</summary>
    private List<FileEntry>? ReadEntries(string path)
    {
        try
        {
            if (JsonNode.Parse(ReadText(path)) is not JsonArray array) return null;
            var entries = new List<FileEntry>();
            foreach (var node in array)
            {
                if (node is not JsonObject raw
                    || raw.Deserialize<ConnectionProfile>(_json) is not { } profile)
                    return null;
                entries.Add(new FileEntry(raw.ContainsKey("Id") ? profile.Id : null, raw, profile));
            }
            return entries;
        }
        catch
        {
            return null;
        }
    }

    private JsonObject ToEntry(ConnectionProfile profile)
        => (JsonObject)JsonSerializer.SerializeToNode(profile, _json)!;

    private void RememberBaseline()
    {
        _baseline.Clear();
        foreach (var profile in _profiles) _baseline[profile.Id] = ToEntry(profile);
    }

    // The file as just read is the baseline. A profile kept though the file
    // lacks it keeps its entry, which tells it from one added here.
    private void RememberBaseline(List<FileEntry> onDisk)
    {
        foreach (var e in onDisk) _baseline[e.Id!.Value] = ToEntry(e.Profile);
    }

    // A profile missing from the file is not proof that it was deleted, so a
    // copy that deletes one lists its Id beside the file. The Id stays until
    // the profile is written again: a window can hold a deleted profile for as
    // long as it is open.
    private static string DeletedPath(string path) => path + ".deleted";

    /// <summary>The Ids on the deleted list. Empty when there is no list. A list
    /// that cannot be opened throws: a save over it would lose the deletions it
    /// holds.
    ///
    /// <para>A list that is not valid JSON (a torn write) used to read as empty,
    /// so every deletion on it was forgotten and a profile another window had
    /// deleted could be written back (public #533). Its bytes are now copied
    /// aside as <c>.corrupt</c>, as the profile file's are, and every Id still
    /// readable in it is kept: the list holds nothing but Ids, so one that can
    /// be read is one that was on it. The next save writes a clean list.</para></summary>
    private static HashSet<Guid> ReadDeleted(string path)
    {
        var file = DeletedPath(path);
        if (!File.Exists(file)) return new();
        var text = ReadText(file);
        try { return JsonSerializer.Deserialize<HashSet<Guid>>(text) ?? new(); }
        catch (JsonException)
        {
            try { File.Copy(file, file + ".corrupt", overwrite: true); } catch { /* best effort */ }
            return GuidText.Matches(text)
                           .Select(m => Guid.TryParse(m.Value, out var id) ? id : Guid.Empty)
                           .Where(id => id != Guid.Empty)
                           .ToHashSet();
        }
    }

    private static readonly System.Text.RegularExpressions.Regex GuidText = new(
        @"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private void WriteDeleted(string path, HashSet<Guid> ids)
    {
        var file = DeletedPath(path);
        if (ids.Count == 0) { File.Delete(file); return; }
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(ids.Order(), _json));
        File.Move(tmp, file, overwrite: true);
    }

    /// <summary>The file's text. Tried again for a short while when the file
    /// is in use: a save in a build without the read lock, or a virus scanner,
    /// has it for a few milliseconds.</summary>
    private static string ReadText(string path) => WhenNotInUse(() => File.ReadAllText(path));

    /// <summary>Run a file operation, again after a short wait while it fails
    /// because the file is in use. About a quarter of a second in all, then
    /// the failure stands. A missing file or folder is not a file in use.</summary>
    private static T WhenNotInUse<T>(Func<T> operation)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return operation(); }
            catch (IOException ex) when (attempt < 6
                && ex is not FileNotFoundException and not DirectoryNotFoundException)
            {
                Thread.Sleep(15 * attempt);
            }
        }
    }

    private static void Unlock(Mutex? held)
    {
        if (held is null) return;
        try { held.ReleaseMutex(); } catch { /* best effort */ }
        held.Dispose();
    }

    /// <summary>A lock on this file's saves and reads that the other running
    /// copies see. False when another copy still held it after a second: a
    /// save must not hang on a lock, and must not write without it either.
    /// True with no lock when the system cannot make one at all; the save
    /// then goes ahead, as it did before there was a lock.</summary>
    private static bool TryLock(string path, out Mutex? taken)
    {
        taken = null;
        try
        {
            var mutex = OpenLock(path);
            try
            {
                if (mutex.WaitOne(1000)) { taken = mutex; return true; }
            }
            catch (AbandonedMutexException)
            {
                taken = mutex;  // its last holder exited without releasing; it is ours
                return true;
            }
            mutex.Dispose();
            return false;
        }
        catch
        {
            return true;
        }
    }

    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Best effort: make an existing secret-bearing file owner-only on
    /// Linux/macOS. Never throws — a file we cannot chmod (not ours, read-only
    /// mount) must not stop a load.</summary>
    private static void RestrictToOwner(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        try
        {
            if (File.GetUnixFileMode(path) != OwnerOnly)
                File.SetUnixFileMode(path, OwnerOnly);
        }
        catch { /* best effort */ }
    }

    /// <summary>The save lock for this file, the same in every running copy
    /// the user has. Not limited to one session: on Linux and macOS a session
    /// is one terminal or one launcher, and a copy started from another would
    /// not see a lock made with the default options.</summary>
    internal static Mutex OpenLock(string path)
    {
        var key = SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path)));
        return new Mutex(false, "Genie5.profiles." + Convert.ToHexString(key, 0, 8),
            new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });
    }

    public ConnectionProfile Add(string name, string host, int port,
                                  string accountName, string plainPassword,
                                  bool isSimutronics = false, string gameCode = "",
                                  string characterName = "", bool autoConnect = false,
                                  ConnectionMode mode = ConnectionMode.DirectSGE)
    {
        var profile = new ConnectionProfile
        {
            Name              = name,
            IsSimutronics     = isSimutronics,
            GameCode          = gameCode,
            CharacterName     = characterName,
            Host              = host,
            Port              = port,
            AccountName       = accountName,
            AutoConnect       = autoConnect,
            Mode              = mode,
            EncryptedPassword = ProfileCrypto.Encrypt(plainPassword)
        };
        if (autoConnect) ClearAutoConnectFor(profile.Id);
        _profiles.Add(profile);
        return profile;
    }

    public void Update(Guid id, string name, bool isSimutronics,
                       string gameCode, string characterName,
                       string host, int port,
                       string accountName, string plainPassword,
                       bool autoConnect = false,
                       ConnectionMode mode = ConnectionMode.DirectSGE)
    {
        var p = _profiles.FirstOrDefault(x => x.Id == id);
        if (p is null) return;
        p.Name          = name;
        p.IsSimutronics = isSimutronics;
        p.GameCode      = gameCode;
        p.CharacterName = characterName;
        p.Host          = host;
        p.Port          = port;
        p.AccountName   = accountName;
        p.Mode          = mode;
        // Encrypting gives new bytes each time. The same password encrypted
        // again would read as changed here and undo one set in another copy.
        if (!string.IsNullOrEmpty(plainPassword) && plainPassword != GetPassword(p))
            p.EncryptedPassword = ProfileCrypto.Encrypt(plainPassword);
        if (autoConnect) ClearAutoConnectFor(id);
        else
            // Turned off again before a save: it clears nothing any more.
            foreach (var (other, by) in _autoConnectClearedFor.ToList())
                if (by == id) _autoConnectClearedFor.Remove(other);
        p.AutoConnect = autoConnect;
    }

    /// <summary>Auto-connect belongs to one profile: turn it off on the others,
    /// remembering which, so a save that cannot write <paramref name="on"/>
    /// can put theirs back.</summary>
    private void ClearAutoConnectFor(Guid on)
    {
        foreach (var other in _profiles)
        {
            if (other.Id == on || !other.AutoConnect) continue;
            other.AutoConnect = false;
            _autoConnectClearedFor[other.Id] = on;
        }
    }

    public ConnectionProfile? GetAutoConnectProfile()
        => _profiles.FirstOrDefault(p => p.AutoConnect);

    /// <summary>
    /// True when <paramref name="id"/> is a profile a <see cref="Save"/> would
    /// write: in the list and not held for a connection after another copy
    /// deleted it. False once another copy has deleted it, as far as the last
    /// <see cref="Refresh"/> or <see cref="Save"/> knows (public #533): a
    /// change made to it then is not saved, so a caller should say so rather
    /// than report success.
    /// </summary>
    public bool IsSaved(Guid id) => !_held.Contains(id) && _profiles.Any(p => p.Id == id);

    public void Remove(Guid id) => _profiles.RemoveAll(p => p.Id == id);

    public string GetPassword(ConnectionProfile profile)
        => ProfileCrypto.Decrypt(profile.EncryptedPassword);

    /// <summary>True when a saved password is still in the format releases
    /// before 5.3 wrote, whose key is a hash of the machine name (public #583).
    /// Reads no keystore.</summary>
    public bool HasOlderFormatLogins
        => _profiles.Any(p => ProfileCrypto.IsLegacy(p.EncryptedPassword));

    /// <summary>
    /// Re-encrypts every older-format saved password under the key the
    /// operating system's keystore holds, and returns how many it changed. The
    /// caller saves. A password that does not open (the machine was renamed
    /// since) is left as it is, and with no usable keystore nothing changes:
    /// the old value keeps working, so nobody is locked out
    /// (see <see cref="KeystoreUnavailableReason"/>).
    ///
    /// <para>The first use asks the keystore, which on Linux and macOS runs a
    /// system tool and may wait on an unlock prompt. Call
    /// <see cref="PrepareKeystore"/> off the UI thread first.</para>
    /// </summary>
    public int UpgradeSavedLogins()
    {
        var changed = 0;
        foreach (var profile in _profiles)
        {
            if (!ProfileCrypto.TryUpgrade(profile.EncryptedPassword, out var upgraded)) continue;
            profile.EncryptedPassword = upgraded;
            changed++;
        }
        return changed;
    }

    /// <summary>Asks the keystore for the key now, so later calls don't wait.
    /// Safe from any thread. True when the keystore can be used.</summary>
    public static bool PrepareKeystore() => ProfileCrypto.KeystoreAvailable;

    /// <summary>Why saved logins cannot use the keystore, or null when they can.</summary>
    public static string? KeystoreUnavailableReason => ProfileCrypto.KeystoreUnavailableReason;

    /// <summary>The keystore's name for messages ("the macOS Keychain").</summary>
    public static string KeystoreName => ProfileCrypto.KeystoreName ?? "the system keystore";
}

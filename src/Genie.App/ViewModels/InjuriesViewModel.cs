using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Genie.Core;
using Genie.Core.Events;
using Genie.Core.Health;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

namespace Genie.App.ViewModels;

/// <summary>
/// Backs the dockable Injuries panel (public issue #18) — a body-part sprite
/// grid fed by the server's injuries dialog
/// (<c>&lt;dialogData id="injuries"&gt;&lt;image id="rightLeg" name="Injury1"/&gt;…</c>).
///
/// Each of DR's 16 hit-test regions (plus the text-only tail) gets a sprite cell whose colour variant
/// encodes the last reading (natural ivory = healthy, yellow→orange→red =
/// wound 1–3, steel blue = scar, purple = nerve damage — nsys can't
/// distinguish wound from scar); the list below the grid spells the same
/// readings out in words, so severity never rides on colour alone. The dialog
/// reflects the player's selected display mode (E/I Wound/Scar/Both — the
/// <c>_injury N</c> radios), and DR re-pushes the full dialog at every login,
/// so a stale panel self-corrects on reconnect.
///
/// The dialog carries ONE reading per region, so a fresh wound on a scarred
/// part never shows there. The player's own `health` / `perceive health`
/// reading names both, and is laid over the dialog's (public #458): the cell
/// then reads "wound (1), scar (1)" and takes the wound's colour.
///
/// Hidden by default; re-open via Window → Injuries.
/// </summary>
public sealed class InjuriesViewModel : ReactiveObject
{
    /// <summary>One body-region cell in the sprite grid / figure.</summary>
    public sealed class InjuryCell : ReactiveObject
    {
        private readonly string _regionId;
        private readonly double _figureCrop;

        /// <summary>DR's region id ("rightArm") — the dialog image's id.</summary>
        public string RegionId => _regionId;

        /// <summary>Short grid label ("R Arm").</summary>
        public string Label    { get; }
        /// <summary>Full region name for tooltips + the summary list ("Right Arm").</summary>
        public string FullName { get; }

        /// <summary>Body-part sprite in the colour variant for the current
        /// reading (see <see cref="Controls.InjurySprites"/>). Null when the
        /// asset pipeline isn't available — the label still renders.</summary>
        [Reactive] public IImage? Sprite        { get; private set; }
        /// <summary>Same variant for the assembled-figure layout: the arm/leg
        /// sprites carry their own built-in hands/feet, cropped here at the
        /// wrist/ankle so the dedicated hand/foot parts take over. Identical
        /// to <see cref="Sprite"/> for every other region.</summary>
        [Reactive] public IImage? FigureSprite  { get; private set; }
        /// <summary>Healthy parts render ghosted so injuries pop at a glance.</summary>
        [Reactive] public double  SpriteOpacity { get; private set; } = HealthyOpacity;
        [Reactive] public IBrush  Foreground    { get; private set; } = HealthyFg;
        [Reactive] public string  Tip           { get; private set; }

        public InjuryCell(string regionId, string label, string fullName, double figureCrop = 1.0)
        {
            _regionId   = regionId;
            _figureCrop = figureCrop;
            Label       = label;
            FullName    = fullName;
            Tip         = $"{fullName} — healthy";
            UpdateSprites(Controls.InjurySprites.Get(regionId, InjuryKind.None, 0));
        }

        /// <summary>What the cell shows: the fresh wound when there is one,
        /// else the scar, else nerve damage.</summary>
        public InjuryKind Kind     { get; private set; } = InjuryKind.None;
        public int        Severity { get; private set; }

        /// <summary>Fresh-wound rank (1–3), 0 for none.</summary>
        public int WoundSeverity { get; private set; }
        /// <summary>Scar rank (1–3), 0 for none. A part can carry a fresh wound
        /// and a scar at once.</summary>
        public int ScarSeverity  { get; private set; }

        /// <summary>The readings in words: "wound (1), scar (1)"; empty when
        /// healthy.</summary>
        public string Description { get; private set; } = "";

        /// <summary>True when part of what is shown comes from the player's
        /// own health reading rather than the server's dialog.</summary>
        public bool UsesReading { get; private set; }

        // The server dialog's single reading, and the wound / scar ranks from
        // the player's own health reading. Kept apart so either can change
        // without losing the other.
        private InjuryKind _dialogKind = InjuryKind.None;
        private int        _dialogSeverity;
        private int        _readWound, _readScar;

        internal InjuryKind DialogKind     => _dialogKind;
        internal int        DialogSeverity => _dialogSeverity;

        /// <summary>The server dialog's reading for this part.</summary>
        internal void Set(InjuryKind kind, int severity)
        {
            _dialogKind     = kind;
            _dialogSeverity = severity;
            Refresh();
        }

        /// <summary>The wound and scar ranks (1–3, 0 = none) from the player's
        /// own health reading.</summary>
        internal void SetReading(int wound, int scar)
        {
            _readWound = Math.Clamp(wound, 0, 3);
            _readScar  = Math.Clamp(scar, 0, 3);
            Refresh();
        }

        // The dialog's own reading wins for its kind (it is the server's
        // current word); the health reading fills in the kind it left out.
        private void Refresh()
        {
            WoundSeverity = _dialogKind == InjuryKind.Wound ? _dialogSeverity : _readWound;
            ScarSeverity  = _dialogKind == InjuryKind.Scar  ? _dialogSeverity : _readScar;
            UsesReading   = (WoundSeverity > 0 && _dialogKind != InjuryKind.Wound)
                         || (ScarSeverity  > 0 && _dialogKind != InjuryKind.Scar);

            (Kind, Severity) =
                WoundSeverity > 0                 ? (InjuryKind.Wound, WoundSeverity)
              : ScarSeverity  > 0                 ? (InjuryKind.Scar, ScarSeverity)
              : _dialogKind == InjuryKind.Damage  ? (InjuryKind.Damage, _dialogSeverity)
              :                                     (InjuryKind.None, 0);

            Description =
                WoundSeverity > 0 && ScarSeverity > 0
                    ? $"{KindWord(InjuryKind.Wound)} ({WoundSeverity}), {KindWord(InjuryKind.Scar)} ({ScarSeverity})"
              : Kind == InjuryKind.None ? ""
              : $"{KindWord(Kind)} ({Severity})";

            UpdateSprites(Controls.InjurySprites.Get(_regionId, Kind, Severity));
            SpriteOpacity = Kind == InjuryKind.None ? HealthyOpacity : 1.0;
            Foreground    = Kind == InjuryKind.None ? HealthyFg : InjuredFg;
            Tip = Kind == InjuryKind.None
                ? $"{FullName} — healthy"
                : $"{FullName} — {Description}";
        }

        private void UpdateSprites(Bitmap? bmp)
        {
            Sprite = bmp;
            FigureSprite = bmp is null || _figureCrop >= 1.0
                ? bmp
                : new CroppedBitmap(bmp, new PixelRect(
                    0, 0, bmp.PixelSize.Width, (int)(bmp.PixelSize.Height * _figureCrop)));
        }

        /// <summary>Display word per kind. Nerve damage is "damage" — the
        /// dialog can't say wound vs scar for nsys (see <see cref="InjuryKind.Damage"/>).</summary>
        internal static string KindWord(InjuryKind kind) => kind switch
        {
            InjuryKind.Wound  => "wound",
            InjuryKind.Scar   => "scar",
            InjuryKind.Damage => "damage",
            _                 => "healthy",
        };

        private const double HealthyOpacity = 0.35;
        private static readonly IBrush HealthyFg = new SolidColorBrush(Color.Parse("#808080"));
        private static readonly IBrush InjuredFg = new SolidColorBrush(Color.Parse("#f0f0f0"));
    }

    // The 16 regions the injuries dialog reports (ids verbatim from the XML;
    // each id doubles as the sprite asset name under Assets/Injuries/). The
    // arm/leg crop fractions are where the wrist/ankle sits in those sprites
    // (they carry built-in hands/feet) — only the figure layout uses them.
    public InjuryCell Head      { get; } = new("head",      "Head",   "Head");
    public InjuryCell Neck      { get; } = new("neck",      "Neck",   "Neck");
    public InjuryCell RightEye  { get; } = new("rightEye",  "R Eye",  "Right Eye");
    public InjuryCell LeftEye   { get; } = new("leftEye",   "L Eye",  "Left Eye");
    public InjuryCell RightArm  { get; } = new("rightArm",  "R Arm",  "Right Arm", 0.84);
    public InjuryCell LeftArm   { get; } = new("leftArm",   "L Arm",  "Left Arm",  0.84);
    public InjuryCell RightHand { get; } = new("rightHand", "R Hand", "Right Hand");
    public InjuryCell LeftHand  { get; } = new("leftHand",  "L Hand", "Left Hand");
    public InjuryCell Chest     { get; } = new("chest",     "Chest",  "Chest");
    public InjuryCell Abdomen   { get; } = new("abdomen",   "Abdomen","Abdomen");
    public InjuryCell Back      { get; } = new("back",      "Back",   "Back");
    public InjuryCell RightLeg  { get; } = new("rightLeg",  "R Leg",  "Right Leg", 0.83);
    public InjuryCell LeftLeg   { get; } = new("leftLeg",   "L Leg",  "Left Leg",  0.83);
    public InjuryCell RightFoot { get; } = new("rightFoot", "R Foot", "Right Foot");
    // KEPT deliberately, though DR appears never to send it (#333): a 1.7 MB
    // recorded session carried 15 injury slots with rightFoot present and
    // leftFoot at zero occurrences. It stays for two reasons — the grid is
    // exactly 4x4 and dropping a cell would leave a hole in the doll, and an
    // absent slot costs nothing at runtime (it renders healthy and updates
    // correctly if DR ever does send one). Removing it would be a cosmetic
    // regression traded for no gain.
    public InjuryCell LeftFoot  { get; } = new("leftFoot",  "L Foot", "Left Foot");
    public InjuryCell Nsys      { get; } = new("nsys",      "Nerves", "Nervous System");
    // Not in the dialog's 16 hit-test regions — DR never sends it there — so the
    // reading comes only from `health` text (and a dialog image if DR ever adds
    // one; the parser's gap report flags that). The tail sprite is placeholder
    // art in the same ivory style so the tint pipeline works.
    public InjuryCell Tail      { get; } = new("tail",      "Tail",   "Tail");

    /// <summary>Grid display order (4 columns): torso row first, then the
    /// paired limbs with the character's RIGHT side leading — the doll
    /// convention (character faces the viewer) carried into a grid.</summary>
    public IReadOnlyList<InjuryCell> Cells { get; }

    private readonly Dictionary<string, InjuryCell> _cells;

    /// <summary>Injured regions in words ("Right Leg — wound (1)"), silhouette
    /// order. Rebuilt on every reading.</summary>
    public ObservableCollection<string> Injured { get; } = new();

    /// <summary>Number of regions currently reading wound or scar — drives the
    /// panel header.</summary>
    [Reactive] public int  Count   { get; private set; }

    /// <summary>True when every region reads healthy — drives the empty-state
    /// placeholder.</summary>
    [Reactive] public bool IsEmpty { get; private set; } = true;

    /// <summary>Says when the health reading behind the wound-and-scar detail
    /// was taken; empty while everything shown is the server dialog's own.
    /// The dialog cannot tell us when a wound it does not show has healed, so
    /// the detail is only as fresh as the last `health`.</summary>
    [Reactive] public string ReadingNote { get; private set; } = "";

    private DateTimeOffset _readingAt;

    private GenieCore? _core;
    private bool _figureLayout;

    /// <summary>Panel layout toggle: true = assembled body figure, false =
    /// the 4×4 part grid (default). Persisted quietly to config
    /// (<c>injurieslayout</c>) — straight to config, not through #config, so
    /// toggling it doesn't spam the Game window (same pattern as the
    /// Experience density slider); seeding from config in
    /// <see cref="Attach"/> is a no-op write.</summary>
    public bool FigureLayout
    {
        get => _figureLayout;
        set
        {
            this.RaiseAndSetIfChanged(ref _figureLayout, value);
            if (_core is not null && value != _core.Config.InjuriesFigureLayout)
            {
                _core.Config.SetSetting("injurieslayout", value ? "figure" : "grid", showException: false);
                _core.Config.Save();
            }
        }
    }

    public InjuriesViewModel()
    {
        Cells = new[]
        {
            Head,     Neck,    Chest,     Back,
            Abdomen,  Nsys,    RightEye,  LeftEye,
            RightArm, LeftArm, RightHand, LeftHand,
            RightLeg, LeftLeg, RightFoot, LeftFoot,
            Tail,
        };
        _cells = new Dictionary<string, InjuryCell>(StringComparer.OrdinalIgnoreCase)
        {
            ["head"] = Head,           ["neck"] = Neck,
            ["rightEye"] = RightEye,   ["leftEye"] = LeftEye,
            ["rightArm"] = RightArm,   ["leftArm"] = LeftArm,
            ["rightHand"] = RightHand, ["leftHand"] = LeftHand,
            ["chest"] = Chest,         ["abdomen"] = Abdomen,
            ["back"] = Back,           ["rightLeg"] = RightLeg,
            ["leftLeg"] = LeftLeg,     ["rightFoot"] = RightFoot,
            ["leftFoot"] = LeftFoot,   ["nsys"] = Nsys,
            ["tail"] = Tail,
        };
    }

    public void Attach(GenieCore core)
    {
        _core = core;

        _figureLayout = core.Config.InjuriesFigureLayout;
        this.RaisePropertyChanged(nameof(FigureLayout));

        core.GameEvents.OfType<InjuryEvent>()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(e => Apply(e.Area, e.Kind, e.Severity));

        // The player's own `health` / `perceive health` reading: the wound and
        // scar the dialog's single reading per part leaves out (#458).
        core.GameEvents.OfType<PatientHealthEvent>()
            .Where(e => e.Health.IsSelf)
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(e => ApplyReading(e.Health));

        // A new session: the health reading laid over the cells was taken on
        // last session's body, possibly another character's. The dialog only
        // drops it for a part whose own reading changes, so drop it all here.
        core.ConnectionState
            .Where(e => e.Kind == Genie.Core.Events.ConnectionEventKind.Connected)
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(_ => ClearReading());

        // Seed from the persistent snapshot — the panel may attach after the
        // login burst already delivered the dialog (GameStateEngine subscribes
        // in GenieCore's ctor, so State.Injuries is ahead of this handler).
        foreach (var kv in core.State.Injuries)
            Apply(kv.Key, kv.Value.Kind, kv.Value.Severity);
        if (core.State.PatientHealth.TryGetValue(PatientHealth.SelfPatient, out var self))
            ApplyReading(self);
    }

    /// <summary>A reading from the server's injuries dialog for one region.</summary>
    internal void Apply(string area, InjuryKind kind, int severity)
    {
        if (!_cells.TryGetValue(area, out var cell)) return;   // unknown region
        if (cell.DialogKind == kind && cell.DialogSeverity == severity) return;   // no change
        // The dialog changed its mind about this part after the health reading
        // was taken, so that reading no longer describes it.
        cell.SetReading(0, 0);
        cell.Set(kind, severity);
        RebuildSummary();
    }

    /// <summary>
    /// Lay the player's own health reading over the dialog's: per region, the
    /// worst fresh wound and the worst scar, folded to the panel's 1–3 ranks.
    /// A region the reading does not list has neither.
    /// </summary>
    public void ApplyReading(PatientHealth chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        if (!chart.IsSelf) return;

        static int Rank(WoundSeverity a, WoundSeverity b)
        {
            var worst = Math.Max((int)a, (int)b);
            return worst == 0 ? 0 : HealthWoundText.RankOf(HealthWoundText.SeverityOfRung(worst));
        }

        foreach (var cell in _cells.Values)
        {
            chart.Regions.TryGetValue(cell.RegionId, out var region);
            cell.SetReading(
                region is null ? 0 : Rank(region[InjuryAxis.FreshExternal], region[InjuryAxis.FreshInternal]),
                region is null ? 0 : Rank(region[InjuryAxis.ScarExternal],  region[InjuryAxis.ScarInternal]));
        }
        _readingAt = chart.CapturedAt;
        RebuildSummary();
    }

    /// <summary>Forget the health reading on every cell; the dialog's own
    /// readings stay.</summary>
    internal void ClearReading()
    {
        foreach (var cell in _cells.Values) cell.SetReading(0, 0);
        RebuildSummary();
    }

    private void RebuildSummary()
    {
        Injured.Clear();
        foreach (var cell in _cells.Values)
        {
            if (cell.Kind == InjuryKind.None) continue;
            Injured.Add($"{cell.FullName} — {cell.Description}");
        }
        Count   = Injured.Count;
        IsEmpty = Injured.Count == 0;

        var usesReading = false;
        foreach (var cell in _cells.Values) usesReading |= cell.UsesReading;
        ReadingNote = usesReading
            ? $"Wound and scar detail from your health check at {_readingAt.ToLocalTime():HH:mm} — type health to refresh."
            : "";
    }
}

using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Genie.Core.Import;
using Genie.Core.Persistence;
using Genie.Core.Substitutes;

namespace Genie.App.Views;

/// <summary>
/// Substitutes editor — replaces matched text in the game stream with a
/// different display value before rendering. Useful for shortening verbose
/// game messages or relabelling terms.
/// </summary>
public partial class SubstitutesPanel : UserControl
{
    public sealed record SubstituteRow(string EnabledGlyph, string Scope, string Pattern, string Replacement, string ClassName);

    private SubstituteEngine?    _engine;
    private Action?              _onChanged;
    private ScopeEditingContext? _scopeCtx;
    private string               _filter = string.Empty;

    /// <summary>Pattern of the rule currently loaded in the editor form. When a
    /// Refresh restores the selection to this same rule (a Find… keystroke,
    /// a toggle), OnSelectionChanged skips the form rewrite so unsaved edits
    /// survive. Null when composing a new entry.</summary>
    private string?              _loadedPattern;

    public SubstitutesPanel()
    {
        InitializeComponent();
        ScopeBox.ItemsSource   = ScopeEditing.Labels;
        ScopeBox.SelectedIndex = 0;   // new rules default to This character (#257)
    }

    public void Initialize(SubstituteEngine engine, Action? onChanged = null,
                           ScopeEditingContext? scopeContext = null)
    {
        _engine    = engine;
        _onChanged = onChanged;
        _scopeCtx  = scopeContext;
        var twoLayers = scopeContext?.TwoLayers == true;
        ScopeGroup.IsVisible = twoLayers;
        ScopeEditing.SetColumnVisible(ItemsList, "Scope", twoLayers);
        ScopeEditing.InitFilter(ScopeFilterBox, twoLayers, Refresh);
        // A re-Initialize (profile switch) must not carry the previous
        // profile's filter or form over — a stale filter renders the new
        // profile's list empty for no visible reason.
        ClearForm();
        ResetFilter();
        Refresh();
    }

    private void Refresh()
    {
        if (_engine is null) return;
        var keep = (ItemsList.SelectedItem as SubstituteRow)?.Pattern;
        ItemsList.ItemsSource = _engine.Rules
            .Where(r => ScopeEditing.PassesFilter(ScopeFilterBox.SelectedIndex, r.Scope))
            .Select(r => new SubstituteRow(r.IsEnabled ? "✓" : "✗", ScopeEditing.RowLabel(r.Scope), r.Pattern, r.Replacement, r.ClassName))
            .Where(r => PanelFilterHelpers.Matches(_filter, r.Pattern, r.Replacement, r.ClassName))
            .ToList();
        if (keep is not null)
        {
            var restored = ((IEnumerable<SubstituteRow>)ItemsList.ItemsSource)
                .FirstOrDefault(r => r.Pattern == keep);
            if (restored is not null) ItemsList.SelectedItem = restored;
            // The filter hid the selected rule — clear the editor pane so it
            // can't keep showing (and saving / deleting) an invisible rule.
            else ClearForm();
        }
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_engine is null || ItemsList.SelectedItem is not SubstituteRow row) return;
        var rule = _engine.Rules.FirstOrDefault(r => r.Pattern == row.Pattern);
        if (rule is null) return;
        if (rule.Pattern == _loadedPattern) return;   // restored selection — keep unsaved edits
        _loadedPattern               = rule.Pattern;
        PatternBox.Text              = rule.Pattern;
        ReplacementBox.Text          = rule.Replacement;
        ClassBox.Text                = rule.ClassName;
        CaseSensitiveCheck.IsChecked = rule.CaseSensitive;
        WholeWordCheck.IsChecked     = rule.WholeWord;
        MultiLineCheck.IsChecked     = rule.MultiLine;
        EnabledCheck.IsChecked       = rule.IsEnabled;
        ScopeBox.SelectedIndex       = ScopeEditing.ToIndex(rule.Scope);
        StatusText.Text              = string.Empty;
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        if (_engine is null) return;
        var pattern       = PatternBox.Text?.Trim() ?? string.Empty;
        var replacement   = ReplacementBox.Text ?? string.Empty;
        var className     = ClassBox.Text?.Trim() ?? string.Empty;
        var caseSensitive = CaseSensitiveCheck.IsChecked == true;
        var wholeWord     = WholeWordCheck.IsChecked == true;
        var multiLine     = MultiLineCheck.IsChecked == true;
        var enabled       = EnabledCheck.IsChecked == true;

        if (string.IsNullOrEmpty(pattern)) { StatusText.Text = "Pattern is required."; return; }

        try { _ = new Regex(pattern); }
        catch (RegexParseException ex) { StatusText.Text = $"Invalid regex: {ex.Message}"; return; }

        var existing = _engine.Rules.FirstOrDefault(r => r.Pattern == pattern);
        _engine.RemoveRule(pattern);
        var added = _engine.AddRule(pattern, replacement, caseSensitive, enabled, className, wholeWord, multiLine);
        added.Scope = _scopeCtx?.TwoLayers == true
            ? ScopeEditing.FromIndex(ScopeBox.SelectedIndex)
            : existing?.Scope ?? RuleScope.Character;
        Refresh();
        _onChanged?.Invoke();
        // Public #22: the master toggle defaults off — say so rather than let a
        // freshly flagged rule fail silently.
        StatusText.Text = multiLine && !_engine.MultiLineEnabled
            ? "Saved. Multi-line matching is off — `#config multiline on` (File ▸ Master Toggles) to enable it."
            : "Saved.";
    }

    private async void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (_engine is null) return;
        if (ItemsList.SelectedItem is not SubstituteRow row) { StatusText.Text = "Select a substitute to delete."; return; }
        var rule = _engine.Rules.FirstOrDefault(r => r.Pattern == row.Pattern);
        if (rule is null) return;

        // Deleting a shared (Global) rule affects every character (#257).
        if (rule.Scope == RuleScope.Global && _scopeCtx?.TwoLayers == true)
        {
            if (this.GetVisualRoot() is not Window owner) return;
            var choice = await ScopeDeleteDialog.Show(owner, rule.Pattern, allowOptOut: true);
            if (choice == ScopeDeleteChoice.Cancel) return;
            if (choice == ScopeDeleteChoice.LocalOptOut)
            {
                LocalOptOut(rule);
                StatusText.Text = "Disabled for this character (still active for everyone else).";
                return;
            }
            _scopeCtx.NoteGlobalDelete?.Invoke(rule.Pattern);
        }

        _engine.RemoveRule(row.Pattern);
        // A deleted per-character override un-shadows its shared twin now (public #315).
        var restored = ScopeEditing.RestoreTwinAfterDelete(_scopeCtx, rule.Scope, row.Pattern);
        ClearForm();
        Refresh();
        _onChanged?.Invoke();
        StatusText.Text = restored ? ScopeEditing.DeletedStatus(row.Pattern, true) : "Deleted.";
    }

    private void OnToggle(object? sender, RoutedEventArgs e)
    {
        if (_engine is null) return;
        if (ItemsList.SelectedItem is not SubstituteRow row) { StatusText.Text = "Select a substitute to toggle."; return; }
        var rule = _engine.Rules.FirstOrDefault(r => r.Pattern == row.Pattern);
        if (rule is null) return;

        // Toggling OFF a shared rule writes the reversible local opt-out (#257).
        if (rule.Scope == RuleScope.Global && _scopeCtx?.TwoLayers == true && rule.IsEnabled)
        {
            LocalOptOut(rule);
            StatusText.Text = "Disabled for this character (still active for everyone else).";
            return;
        }

        rule.IsEnabled = !rule.IsEnabled;
        Refresh();
        // The restored selection skips the form rewrite (unsaved-edit guard),
        // so sync the checkbox to the new state explicitly.
        EnabledCheck.IsChecked = rule.IsEnabled;
        _onChanged?.Invoke();
        StatusText.Text = $"Substitute {(rule.IsEnabled ? "enabled" : "disabled")}.";
    }

    /// <summary>Shadow a shared substitute with a disabled this-character copy;
    /// the shared rule stays in the global file via the save merge (#257).</summary>
    private void LocalOptOut(SubstituteRule rule)
    {
        if (_engine is null) return;
        _engine.RemoveRule(rule.Pattern);
        _engine.AddRule(rule.Pattern, rule.Replacement, rule.CaseSensitive,
                        isEnabled: false, rule.ClassName, rule.WholeWord, rule.MultiLine).Scope = RuleScope.Character;
        ClearForm();
        Refresh();
        _onChanged?.Invoke();
    }

    private void OnAdd  (object? sender, RoutedEventArgs e) => ClearForm();
    private void OnClear(object? sender, RoutedEventArgs e) => ClearForm();

    private void OnFilterChanged(object? sender, TextChangedEventArgs e)
    {
        _filter = FilterBox.Text ?? string.Empty;
        Refresh();
    }

    /// <summary>Drop any active Find… filter (profile switch / import) so the
    /// list renders in full and status counts match what's visible.</summary>
    private void ResetFilter()
    {
        _filter        = string.Empty;
        FilterBox.Text = string.Empty;
    }

    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        if (_engine is null) return;
        var parent = this.GetVisualRoot() as Window;
        if (parent?.StorageProvider is not { } sp) return;

        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title         = "Import Substitutes",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Substitute files") { Patterns = ["*.cfg", "*.txt"] }
            }
        });
        if (files is null || files.Count == 0) return;

        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        var result = Genie4Importer.ImportSubstitutes(path, _engine, ImportMode.Merge);
        // Show the full post-import list — a still-active filter makes the
        // status count look like a failed import; the merge may also have
        // rewritten the rule loaded in the form, so drop that too.
        ClearForm();
        ResetFilter();
        Refresh();
        _onChanged?.Invoke();
        StatusText.Text = result.Skipped > 0
            ? $"Imported {result.Imported} substitute(s), skipped {result.Skipped}."
            : $"Imported {result.Imported} substitute(s).";
    }

    private void ClearForm()
    {
        _loadedPattern               = null;
        ItemsList.SelectedItem       = null;
        PatternBox.Text              = string.Empty;
        ReplacementBox.Text          = string.Empty;
        ClassBox.Text                = string.Empty;
        CaseSensitiveCheck.IsChecked = false;
        WholeWordCheck.IsChecked     = false;
        MultiLineCheck.IsChecked     = false;
        EnabledCheck.IsChecked       = true;
        ScopeBox.SelectedIndex       = 0;   // new rules default to This character
        StatusText.Text              = string.Empty;
    }
}

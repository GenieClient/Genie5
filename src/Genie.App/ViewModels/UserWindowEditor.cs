using Genie.Core.Layout;

namespace Genie.App.ViewModels;

/// <summary>
/// What Configuration ▸ Layout ▸ Windows needs to add and remove windows of
/// the player's own (public #500, Genie 4's UCWindows Add / Remove). Given to
/// the page only when it edits the live windows, those of the profile this
/// window is using: the buttons act on windows on screen.
/// </summary>
/// <param name="Add">Create the named window and show it, as <c>#window add</c>
/// does; returns its settings, or an error to show instead.</param>
/// <param name="CanRemove">Whether the window with this id is one of the
/// player's own (made by Add, <c>#window add</c> or <c>#echo &gt;name</c>).</param>
/// <param name="Remove">Close and forget a window of the player's own.</param>
public sealed record UserWindowEditor(
    Func<string, (WindowSettings? Settings, string? Error)> Add,
    Func<string, bool> CanRemove,
    Func<string, bool> Remove);

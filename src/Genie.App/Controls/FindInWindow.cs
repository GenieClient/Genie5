using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Genie.App.Docking;

namespace Genie.App.Controls;

/// <summary>
/// Visual-side glue for the in-window Find bar (#120). Two attached
/// properties, both taking the tool's <see cref="FindInWindowModel"/>:
///
/// <list type="bullet">
///   <item><see cref="BoxModelProperty"/> — set on the find TextBox: focuses
///         + selects-all whenever the bar opens, and maps Enter → older match,
///         Shift+Enter → newer match, Esc → close.</item>
///   <item><see cref="ScrollModelProperty"/> — set on the window's
///         ScrollViewer: on every jump, brings the matched line's container
///         into view and selects the matched range in its
///         SelectableTextBlock so the hit is visible at a glance. Works
///         because the line hosts are non-virtualised (same assumption
///         AutoScrollBehavior already relies on).</item>
/// </list>
///
/// Set once from a DataTemplate. The model belongs to the tool and outlives
/// every view built for it: a layout load, a float or a re-dock throws the
/// view away and builds another. So a control listens to its model only while
/// it is in a window (see <see cref="Link"/>). A handler left on the model
/// would keep the discarded control alive, and through its parents the whole
/// discarded layout with every line its windows held.
/// (Auto-follow of new lines can fight a jump while text is streaming in;
/// pairing Find with Pause Scrolling is the intended workflow for that.)
/// </summary>
public static class FindInWindow
{
    public static readonly AttachedProperty<FindInWindowModel?> BoxModelProperty =
        AvaloniaProperty.RegisterAttached<TextBox, FindInWindowModel?>(
            "BoxModel", typeof(FindInWindow));

    public static readonly AttachedProperty<FindInWindowModel?> ScrollModelProperty =
        AvaloniaProperty.RegisterAttached<ScrollViewer, FindInWindowModel?>(
            "ScrollModel", typeof(FindInWindow));

    public static FindInWindowModel? GetBoxModel(AvaloniaObject o)            => o.GetValue(BoxModelProperty);
    public static void SetBoxModel(AvaloniaObject o, FindInWindowModel? v)    => o.SetValue(BoxModelProperty, v);

    public static FindInWindowModel? GetScrollModel(AvaloniaObject o)         => o.GetValue(ScrollModelProperty);
    public static void SetScrollModel(AvaloniaObject o, FindInWindowModel? v) => o.SetValue(ScrollModelProperty, v);

    // One link per control, made the first time the property is set on it.
    // Keyed weakly, so the tables never keep a control alive themselves.
    private static readonly ConditionalWeakTable<TextBox, Link>      BoxLinks    = new();
    private static readonly ConditionalWeakTable<ScrollViewer, Link> ScrollLinks = new();

    static FindInWindow()
    {
        BoxModelProperty.Changed.AddClassHandler<TextBox>((box, e) =>
            BoxLinks.GetValue(box, NewBoxLink).SetModel(e.NewValue as FindInWindowModel));

        ScrollModelProperty.Changed.AddClassHandler<ScrollViewer>((sv, e) =>
            ScrollLinks.GetValue(sv, NewScrollLink).SetModel(e.NewValue as FindInWindowModel));
    }

    private static Link NewBoxLink(TextBox box)
    {
        // Focus the box when the bar opens. Posted so the bar's
        // IsVisible change has applied before Focus() runs.
        PropertyChangedEventHandler onModelChanged = (sender, args) =>
        {
            if (args.PropertyName == nameof(FindInWindowModel.IsOpen)
                && sender is FindInWindowModel { IsOpen: true })
                Dispatcher.UIThread.Post(() =>
                {
                    box.Focus();
                    box.SelectAll();
                });
        };

        // The keys act on whichever model the box has now, so this handler is
        // added once per box however often the model changes.
        box.AddHandler(InputElement.KeyDownEvent, (_, ke) =>
        {
            if (GetBoxModel(box) is not { } model) return;
            switch (ke.Key)
            {
                case Key.Escape:
                    model.IsOpen = false;
                    ke.Handled = true;
                    break;
                case Key.Enter when ke.KeyModifiers.HasFlag(KeyModifiers.Shift):
                    model.NewerCommand.Execute(null);
                    ke.Handled = true;
                    break;
                case Key.Enter:
                    model.OlderCommand.Execute(null);
                    ke.Handled = true;
                    break;
            }
        }, RoutingStrategies.Tunnel);

        return new Link(box,
            model => model.PropertyChanged += onModelChanged,
            model => model.PropertyChanged -= onModelChanged);
    }

    private static Link NewScrollLink(ScrollViewer sv)
    {
        Action<FindInWindowModel.Match> onJump =
            match => Dispatcher.UIThread.Post(() => Jump(sv, match));

        return new Link(sv,
            model => model.JumpRequested += onJump,
            model => model.JumpRequested -= onJump);
    }

    /// <summary>
    /// Keeps one control subscribed to its find model for exactly as long as
    /// the control is in a window: subscribed on attach, unsubscribed on
    /// detach, and moved over when the property is given another model. The
    /// control may hold the model; the model must never be left holding the
    /// control.
    /// </summary>
    private sealed class Link
    {
        private readonly Action<FindInWindowModel> _subscribe;
        private readonly Action<FindInWindowModel> _unsubscribe;
        private FindInWindowModel? _model;    // what the attached property holds
        private FindInWindowModel? _hooked;   // what we are subscribed to right now
        private bool _inWindow;

        public Link(Control control,
                    Action<FindInWindowModel> subscribe,
                    Action<FindInWindowModel> unsubscribe)
        {
            _subscribe   = subscribe;
            _unsubscribe = unsubscribe;
            _inWindow    = control.IsAttachedToVisualTree();
            control.AttachedToVisualTree   += (_, _) => { _inWindow = true;  Sync(); };
            control.DetachedFromVisualTree += (_, _) => { _inWindow = false; Sync(); };
        }

        public void SetModel(FindInWindowModel? model)
        {
            _model = model;
            Sync();
        }

        private void Sync()
        {
            var want = _inWindow ? _model : null;
            if (ReferenceEquals(want, _hooked)) return;
            if (_hooked is not null) _unsubscribe(_hooked);
            _hooked = want;
            if (_hooked is not null) _subscribe(_hooked);
        }
    }

    private static void Jump(ScrollViewer sv, FindInWindowModel.Match match)
    {
        var items = sv.GetVisualDescendants().OfType<ItemsControl>().FirstOrDefault();
        var container = items?.ContainerFromIndex(match.Line);
        if (container is null) return;   // line no longer in the buffer window

        container.BringIntoView();

        // Select the matched range so the hit is visually obvious (renders
        // with the SelectionBrush; Ctrl+C would even copy it).
        var stb = container.GetVisualDescendants().OfType<SelectableTextBlock>().FirstOrDefault();
        if (stb is not null)
        {
            stb.SelectionStart = match.Col;
            stb.SelectionEnd   = match.Col + match.Length;
        }
    }
}

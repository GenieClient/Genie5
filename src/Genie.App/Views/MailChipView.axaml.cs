using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Genie.App.Views;

/// <summary>Code-behind for <c>MailChipView.axaml</c> — the mail-waiting chip
/// on the hands strip. All state lives on <c>IconBarViewModel</c>.</summary>
public partial class MailChipView : UserControl
{
    public MailChipView() => AvaloniaXamlLoader.Load(this);
}

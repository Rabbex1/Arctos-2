using Arctos.Options;
using System.Windows;

namespace Arctos.Shell.Options;

public partial class OptionsDialog : Window
{
    public OptionsView View { get; }

    public OptionsDialog(IOptionsService service, Action<OptionsSnapshot>? preview = null)
    {
        InitializeComponent();
        Page.Content = View = new OptionsView(service, preview);
    }

    private void Apply(object sender, RoutedEventArgs e) => View.Apply();

    private void Accept(object sender, RoutedEventArgs e)
    {
        if (View.Apply()) DialogResult = true;
    }

    private void Restore(object sender, RoutedEventArgs e) => View.RestoreDefaults();

    private void Cancel(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        View.CancelPreview();
        base.OnClosed(e);
    }
}

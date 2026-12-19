using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Arctos.Forms.Wpf;

/// <summary>WPF clipboard access and opt-in compact-field shortcuts.</summary>
public static class BrushClipboardAdapter
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(BrushClipboardAdapter), new PropertyMetadata(false, EnabledChanged));
    private static readonly DependencyProperty BusyProperty = DependencyProperty.RegisterAttached(
        "Busy", typeof(bool), typeof(BrushClipboardAdapter), new PropertyMetadata(false));
    public static bool GetEnabled(DependencyObject value) => (bool)value.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject value, bool enabled) => value.SetValue(EnabledProperty, enabled);
    private static void EnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not Button button) return;
        button.PreviewKeyDown -= KeyDown;
        if ((bool)e.NewValue) button.PreviewKeyDown += KeyDown;
    }
    private static async void KeyDown(object sender, KeyEventArgs e)
    {
        var button = (Button)sender;
        // Never intercept text descendants, other controls, or shortcuts elsewhere in the window.
        if (!ReferenceEquals(Keyboard.FocusedElement, button) || Keyboard.Modifiers != ModifierKeys.Control ||
            e.Key is not (Key.C or Key.V) || button.DataContext is not InputBrushVM input) return;
        e.Handled = true;
        if (e.IsRepeat || (bool)button.GetValue(BusyProperty)) return;
        button.SetValue(BusyProperty, true);
        try
        {
            string? error;
            if (e.Key == Key.C)
            {
                if (BrushClipboard.TryCopy(input, false, out var text, out var validation)) error = await WriteAsync(text);
                else error = validation;
            }
            else
            {
                var result = await ReadAsync();
                if (!button.IsLoaded || !ReferenceEquals(button.DataContext, input)) return;
                error = result.Error;
                if (error is null && !BrushClipboard.TryPaste(input, result.Text, false, out var validation)) error = validation;
            }
            if (error is not null && button.IsLoaded)
            {
                var owner = Window.GetWindow(button);
                if (owner is not null) MessageBox.Show(owner, error, "Brush clipboard", MessageBoxButton.OK, MessageBoxImage.Warning);
                else MessageBox.Show(error, "Brush clipboard", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        finally { button.SetValue(BusyProperty, false); }
    }

    public static async Task<(string? Text, string? Error)> ReadAsync()
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                var text = Clipboard.GetText(TextDataFormat.UnicodeText);
                return string.IsNullOrWhiteSpace(text) ? (null, "The clipboard does not contain a brush description.") : (text, null);
            }
            catch (ExternalException) { if (attempt < 2) await Task.Delay(40); }
            catch (Exception ex) when (ex is SecurityException or InvalidOperationException)
            { return (null, "Clipboard access is unavailable. Please try again."); }
        }
        return (null, "The clipboard is busy. Please try Paste again.");
    }
    public static async Task<string?> WriteAsync(string text)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try { Clipboard.SetText(text, TextDataFormat.UnicodeText); return null; }
            catch (ExternalException) { if (attempt < 2) await Task.Delay(40); }
            catch (Exception ex) when (ex is SecurityException or InvalidOperationException)
            { return "Clipboard access is unavailable. Please try again."; }
        }
        return "The clipboard is busy. Please try Copy again.";
    }
}

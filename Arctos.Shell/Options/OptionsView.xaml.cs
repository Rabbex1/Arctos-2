using Arctos.Forms;
using Arctos.Options;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Arctos.Shell.Options;

public partial class OptionsView : UserControl
{
    private readonly IOptionsService _service;
    private readonly OptionsEdit _edit;
    private readonly Action<OptionsSnapshot>? _preview;
    private readonly Dictionary<string, TreeViewItem> _navigation = [];
    private readonly Dictionary<string, FrameworkElement> _elements = [];
    private readonly Dictionary<string, DataInputWrapperVM> _editors = [];
    private readonly Dictionary<string, string> _errors = [];
    private string _selected = "";
    private bool _building;

    private sealed record Row(OptionDefinition Field, DataInputWrapperVM Input)
    {
        public bool Browse => Field.Editor == "folder";
        public bool IsCheckBox => Input is InputBoolVM;
        public bool HasDescription => Field.Description != null;
    }

    public OptionsView(IOptionsService service, Action<OptionsSnapshot>? preview = null)
    {
        _service = service;
        _edit = service.BeginEdit();
        _preview = preview;
        InitializeComponent();
        Build();
        Feedback.Text = string.Join(Environment.NewLine, service.Diagnostics);
    }

    private void Build()
    {
        _building = true;
        _navigation.Clear();
        _elements.Clear();
        _editors.Clear();
        _errors.Clear();
        Rows.Children.Clear();
        Navigation.Items.Clear();
        var root = new TreeViewItem { Header = "All options", IsExpanded = true, Tag = "" };
        Navigation.Items.Add(root);
        _navigation.Add("", root);
        foreach (var section in _service.Definition.Sections)
            AddGroup(section, root, Rows);

        _building = false;
        RefreshConditions();
        Navigate(_selected);
    }

    private InputGroupVM AddGroup(OptionDefinition node, TreeViewItem parent, Panel panel)
    {
        var item = new TreeViewItem { Header = node.Label, Tag = node.Path, Padding = new Thickness(4) };
        parent.Items.Add(item);
        _navigation.Add(node.Path, item);
        var group = new StackPanel { Tag = node.Path, Margin = new Thickness(0, 8, 0, 8) };
        _elements.Add(node.Path, group);
        panel.Children.Add(group);
        group.Children.Add(new TextBlock
        {
            Text = node.Label, FontWeight = FontWeights.SemiBold,
            FontSize = panel == Rows ? 17 : 15, Margin = new Thickness(0, 4, 0, 6)
        });
        if (node.Description != null)
            group.Children.Add(new TextBlock { Text = node.Description, TextWrapping = TextWrapping.Wrap,
                Opacity = 0.8, Margin = new Thickness(0, 0, 0, 8) });

        var body = new StackPanel { Margin = new Thickness(16, 0, 0, 0) };
        group.Children.Add(body);
        var inputs = new List<DataInputWrapperVM>();
        foreach (var child in node.Items)
        {
            if (child.IsGroup)
            {
                inputs.Add(AddGroup(child, item, body));
                continue;
            }
            var input = OptionsEditors.Create(child, _edit.Get<object>(child.Path), value => Change(child, value));
            input.Id = child.Path;
            _editors.Add(child.Path, input);
            inputs.Add(input);
            var row = new ContentControl
            {
                Content = new Row(child, input),
                ContentTemplate = (DataTemplate)Resources["OptionRow"],
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Tag = child.Path
            };
            row.SetValue(System.Windows.Automation.AutomationProperties.AutomationIdProperty, child.Path);
            body.Children.Add(row);
            _elements.Add(child.Path, row);
        }
        var result = new InputGroupVM(node.Label, (node.Label, inputs)) { Id = node.Path };
        group.DataContext = result;
        return result;
    }

    private void Change(OptionDefinition field, object value)
    {
        if (_building) return;
        try
        {
            _edit.Set(field.Path, value);
            _errors.Remove(field.Path);
        }
        catch (InvalidDataException ex)
        {
            _errors[field.Path] = ex.Message;
        }
        Feedback.Text = _errors.Values.FirstOrDefault() ?? "";
        RefreshConditions();
        if (_errors.Count == 0) _preview?.Invoke(_edit.Snapshot);
    }

    private void RefreshConditions()
    {
        bool Matches(OptionCondition? test) => test?.Matches(_edit) ?? true;

        void Refresh(OptionDefinition node, bool visible, bool enabled)
        {
            visible &= Matches(node.VisibleWhen);
            enabled &= Matches(node.EnabledWhen);
            var element = _elements[node.Path];
            element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (node.IsGroup)
            {
                var item = _navigation[node.Path];
                item.Visibility = element.Visibility;
                element.IsEnabled = enabled;
                foreach (var child in node.Items) Refresh(child, visible, enabled);
            }
            else
            {
                _editors[node.Path].IsEnabled = enabled;
            }
        }

        foreach (var section in _service.Definition.Sections)
        {
            Refresh(section, true, true);
            if (_selected.Length != 0 && _selected != section.Path && !_selected.StartsWith(section.Path + ".", StringComparison.Ordinal))
                _elements[section.Path].Visibility = Visibility.Collapsed;
        }
        if (_navigation[_selected].Visibility != Visibility.Visible) Navigate("");
    }

    private void SelectPage(object sender, RoutedPropertyChangedEventArgs<object> args)
    {
        if (!_building && args.NewValue is TreeViewItem { Tag: string path }) Navigate(path);
    }

    private void Navigate(string path)
    {
        _selected = path;
        var selected = _navigation[path];
        Heading.Text = (string)selected.Header;
        ResetPage.Visibility = path.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var section in _service.Definition.Sections)
        {
            var show = path.Length == 0 || path == section.Path || path.StartsWith(section.Path + ".", StringComparison.Ordinal);
            _elements[section.Path].Visibility = show ? _navigation[section.Path].Visibility : Visibility.Collapsed;
        }
        for (var parent = selected.Parent as TreeViewItem; parent != null; parent = parent.Parent as TreeViewItem)
            parent.IsExpanded = true;
        selected.IsSelected = true;
        Scroller.ScrollToHome();
        if (path.Length != 0)
            Dispatcher.InvokeAsync(() => _elements[path].BringIntoView(new Rect(0, 0, 1, 1)),
                System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void ResetField(object sender, RoutedEventArgs e) => RestoreDefaults(((Row)((Button)sender).DataContext).Field.Path);
    private void ResetSection(object sender, RoutedEventArgs e) => RestoreDefaults(_selected);

    public void RestoreDefaults(string? path = null)
    {
        // A section reset can be invoked while another section still owns a LostFocus binding.
        if (path != null && !FlushEditors(path)) return;
        _edit.RestoreDefaults(path);
        Build();
        Feedback.Text = "";
        _preview?.Invoke(_edit.Snapshot);
    }

    private static IEnumerable<TextBox> TextEditors(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is TextBox box) yield return box;
            else
                foreach (var nested in TextEditors(child)) yield return nested;
        }
    }

    private bool FlushEditors(string? resetting = null)
    {
        Dispatcher.VerifyAccess();
        try
        {
            foreach (var (path, editor) in _editors)
            {
                if (resetting != null && (path == resetting || path.StartsWith(resetting + ".", StringComparison.Ordinal)))
                    continue;
                foreach (var box in TextEditors(_elements[path]))
                {
                    box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                    if (Validation.GetHasError(box))
                        throw new InvalidDataException($"{path}: {Validation.GetErrors(box)[0].ErrorContent}");
                }
                if (editor is InputIntRangeVM range && !range.ValidateText(range.StringValue).IsValid)
                    throw new InvalidDataException($"{path}: Enter a number within the allowed range.");
            }
            foreach (var (path, error) in _errors)
                if (resetting == null || path != resetting && !path.StartsWith(resetting + ".", StringComparison.Ordinal))
                    throw new InvalidDataException(error);
            return true;
        }
        catch (InvalidDataException ex)
        {
            Feedback.Text = ex.Message;
            return false;
        }
    }

    public bool Apply()
    {
        if (!FlushEditors()) return false;
        try
        {
            _edit.Apply();
            Feedback.Text = "";
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Feedback.Text = ex.Message;
            return false;
        }
    }

    public void CancelPreview() => _preview?.Invoke(_service.Current);
}

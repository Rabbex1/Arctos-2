using Arctos.Options;
using Arctos.Shell.Options;
using CommunityToolkit.Mvvm.Messaging;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Arctos.Forms.Wpf.TestHarness;

internal static class OptionsChecks
{
    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
    }

    private static IEnumerable<T> Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T item) yield return item;
            foreach (var nested in Find<T>(child)) yield return nested;
        }
    }

    private static T Control<T>(OptionsDialog dialog, string path) where T : FrameworkElement
    {
        dialog.UpdateLayout();
        var row = Find<ContentControl>(dialog).Single(control => AutomationProperties.GetAutomationId(control) == path);
        return Find<T>(row).First();
    }

    private static void Click(OptionsDialog dialog, string name)
    {
        var button = (Button)dialog.FindName(name);
        button.Focus();
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Edit(OptionsService service, Action<OptionsDialog> interact, Action<OptionsSnapshot>? preview = null)
    {
        var dialog = new OptionsDialog(service, preview) { ShowActivated = false, ShowInTaskbar = false };
        Exception? failure = null;
        dialog.ContentRendered += (_, _) =>
        {
            try { interact(dialog); }
            catch (Exception ex) { failure = ex; }
            finally { if (dialog.IsVisible) dialog.Close(); }
        };
        dialog.ShowDialog();
        if (failure != null) throw new InvalidOperationException("Options dialog check failed.", failure);
    }

    private static void CheckDefinitionAndLists(string folder)
    {
        var file = Path.Combine(folder, "settings.defaults.json");
        var messenger = new WeakReferenceMessenger();
        foreach (var invalid in new[]
        {
            """{"default":"blue","choices":["red"]}""",
            """{"default":2,"min":3}""",
            """{"default":true,"visibleWhen":{"path":"test.missing","equals":true}}""",
            """{"default":"abc","editor":"unknown"}""",
            """{"default":true,"extra":1}"""
        })
        {
            File.WriteAllText(file, """{"test":{"items":{"invalid":""" + invalid + "}}}");
            try
            {
                _ = new OptionsService("Validation", messenger, folder, folder);
                throw new InvalidOperationException("Accepted a bad shipped definition.");
            }
            catch (InvalidDataException ex)
            {
                Check(ex.Message.Contains("test.invalid") && ex.Message.Contains("settings.defaults.json"), "Diagnostic path");
            }
        }

        File.WriteAllText(file, """
            {"test":{"items":{
                "list":["one","two"],
                "factor":{"default":0.5,"min":0,"max":1},
                "detail":{"default":"a","visibleWhen":{"path":"test.list","equals":["one","two"]}}
            }}}
            """);
        var service = new OptionsService("Lists", messenger, folder, folder);
        var edit = service.BeginEdit();
        var outdated = service.BeginEdit();
        var snapshot = service.Current;
        var list = new[] { "two", "one" };
        edit.Set("test.list", list);
        list[0] = "changed outside";
        edit.Set("test.factor", 0.75);
        edit.Apply();
        Check(snapshot.Get<System.Collections.Immutable.ImmutableArray<string>>("test.list")[0] == "one", "Immutable list");
        var reloaded = new OptionsService("Lists", messenger, folder, folder);
        Check(reloaded.Current.Get<System.Collections.Immutable.ImmutableArray<string>>("test.list").SequenceEqual(["two", "one"])
            && reloaded.Current.Get<double>("test.factor") == 0.75, "Atomic list and number");
        outdated.Set("test.detail", "stale");
        try { outdated.Apply(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Stale draft overwrote a newer commit.");
    }

    public static int Run()
    {
        var root = Directory.CreateTempSubdirectory("arctos-options-");
        var report = new List<string>();
        try
        {
            var messenger = new WeakReferenceMessenger();
            var user = Path.Combine(root.FullName, "Harness", "settings.json");
            var defaults = Path.Combine(AppContext.BaseDirectory, "settings.defaults.json");
            var shipped = File.ReadAllText(defaults);
            var service = new OptionsService("Harness", messenger, localAppData: root.FullName);
            const string size = "editor.fontSize";
            const string response = "deviceLogging.automaticCapture.deviceResponses";
            const string theme = "appearance.theme";
            Check(service.Current.Get<string>(theme) == "system" && service.Current.Get<string>("deviceLogging.mode") == "ask"
                && !File.Exists(user) && Application.Current.Windows.Count == 0, "First launch");
            report.Add("Startup before windows, no overrides");

            var messages = new List<SettingsChangedMessage>();
            messenger.Register<SettingsChangedMessage>(messages, (_, message) =>
            {
                Check(service.Current == message.Current && Application.Current.Dispatcher.CheckAccess(), "Snapshot publication");
                messages.Add(message);
            });
            Edit(service, dialog =>
            {
                var section = Find<TreeViewItem>(dialog).Single(item => item.Tag is "editor");
                section.IsSelected = true;
                Check(Control<TextBox>(dialog, size).IsVisible && !Control<ComboBox>(dialog, theme).IsVisible, "Section selection");
                Control<CheckBox>(dialog, "editor.lineNumbers").IsChecked = false;
                Check(!Control<ComboBox>(dialog, theme).IsVisible, "Other pages stay hidden on edit");
                Check(Control<ComboBox>(dialog, "editor.font").Items.Count > 0, "Font choices");
                var all = Find<TreeViewItem>(dialog).Single(item => item.Tag is "");
                all.IsSelected = true;
                var enabled = Control<CheckBox>(dialog, "recovery.backupDrafts");
                enabled.IsChecked = false;
                Check(!Control<TextBox>(dialog, "recovery.intervalMinutes").IsEnabled, "Dependent editor");
                enabled.IsChecked = true;
                Check(Control<TextBox>(dialog, "recovery.intervalMinutes").IsEnabled, "Enable in draft");
                var folder = Control<TextBox>(dialog, "folders.captures");
                folder.Text = root.FullName;
                folder.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                Check(service.Current.Get<string>("folders.captures") == "", "Folder draft");
                Control<ComboBox>(dialog, theme).SelectedIndex = 2;
                dialog.Close();
            });
            Check(messages.Count == 0 && !File.Exists(user), "Close after changing controls");
            report.Add("Tree navigation, conditional controls, fonts, folder, discard on close");
            var original = service.Current;
            var preview = "";
            Edit(service, dialog =>
            {
                var text = Control<TextBox>(dialog, size);
                var check = Control<CheckBox>(dialog, response);
                text.Text = "16";
                check.IsChecked = true;
                Click(dialog, "ApplyButton");
                Check(service.Current.Get<int>(size) == 16 && service.Current.Get<bool>(response), "Apply edits");
                Check(messages.Count == 1 && messages[0].ChangedPaths.ToHashSet().SetEquals([size, response]), "Changed paths");
                Check(JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText(user)),
                    JsonNode.Parse("""{"editor":{"fontSize":16},"deviceLogging":{"automaticCapture":{"deviceResponses":true}}}""")), "Minimal JSON");
                Check(original.Get<int>(size) == 14 && text.Text == "16" && check.IsChecked == true, "Existing controls");
                Check(Task.Run(() =>
                {
                    var state = service.Current;
                    return state.Get<int>(size) == 16 && state.Get<bool>(response);
                }).Result, "Worker snapshot");
                Click(dialog, "ApplyButton");
                Check(messages.Count == 1, "No-op broadcast");
                var combo = Control<ComboBox>(dialog, theme);
                combo.SelectedIndex = 2;
                Check(preview == "dark" && service.Current.Get<string>(theme) == "system", "Preview isolation");
                Click(dialog, "ApplyButton");
                combo.SelectedIndex = 1;
                Check(preview == "light" && messages.Count == 2, "Second preview");
                Click(dialog, "CancelButton");
            }, draft => preview = draft.Get<string>(theme));
            Check(preview == "dark" && messages.Count == 2, "Cancel after Apply");
            report.Add("Apply, two paths, minimal JSON, no-op, worker, preview rollback");

            Edit(service, dialog =>
            {
                var text = Control<TextBox>(dialog, size);
                Check(text.Text == "16" && Control<CheckBox>(dialog, response).IsChecked == true, "Reopen");
                text.Text = "99";
                Click(dialog, "OkButton");
                Check(dialog.IsVisible && messages.Count == 2 && service.Current.Get<int>(size) == 16, "Invalid input");
                text.Text = "17";
                dialog.Close();
            });
            var before = File.ReadAllText(user);
            Edit(service, dialog =>
            {
                Check(Control<TextBox>(dialog, size).Text == "16", "Discard on X");
                Control<TextBox>(dialog, size).Text = "18";
                using var locked = File.Open(user, FileMode.Open, FileAccess.Read, FileShare.Read);
                Click(dialog, "ApplyButton");
                Check(service.Current.Get<int>(size) == 16 && dialog.IsVisible && messages.Count == 2, "Failed save");
            });
            Check(File.ReadAllText(user) == before, "File changed on failed write");
            Edit(service, dialog =>
            {
                Control<ComboBox>(dialog, theme).SelectedIndex = 0;
                Click(dialog, "OkButton");
                Check(!dialog.IsVisible && messages.Count == 3, "OK");
            });
            report.Add("Reopen, invalid input, title-bar close, locked save, OK");

            var updated = JsonNode.Parse(shipped)!;
            var fields = updated["editor"]!["items"]!;
            fields["newSetting"] = false;
            fields["lineNumbers"] = false;
            File.WriteAllText(Path.Combine(root.FullName, "settings.defaults.json"), updated.ToJsonString());
            OptionsService Load(string id = "Harness") => new(id, messenger, root.FullName, root.FullName);
            service = Load();
            Check(Load("Second").Current.Get<int>(size) == 14, "Application isolation");
            Check(service.Current.Get<bool>(response) && service.Current.Get<int>(size) == 16
                && !service.Current.Get<bool>("editor.lineNumbers"), "Upgrade");
            Edit(service, dialog =>
            {
                Check(Control<CheckBox>(dialog, "editor.newSetting").IsChecked == false, "JSON-only editor");
                dialog.View.RestoreDefaults(size);
                Click(dialog, "ApplyButton");
                Check(JsonNode.Parse(File.ReadAllText(user))!["editor"] == null, "Field reset");
                Control<TextBox>(dialog, size).Text = "20";
                dialog.View.RestoreDefaults("deviceLogging");
                Click(dialog, "ApplyButton");
                Check(JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText(user)), JsonNode.Parse("""{"editor":{"fontSize":20}}""")), "Section reset");
                Click(dialog, "DefaultsButton");
                Check(service.Current.Get<int>(size) == 20, "Draft defaults");
                Click(dialog, "ApplyButton");
                Check(JsonNode.Parse(File.ReadAllText(user))!.AsObject().Count == 0, "Full reset");
            });
            report.Add("Updated defaults, JSON-only editor, second identity, field/section/all reset");

            File.WriteAllText(user, """{"deviceLogging":{"mode":"retired"},"editor":{"fontSize":true,"wrap":true,"gone":1}}""");
            service = Load();
            Check(service.Diagnostics.Count == 3 && service.Current.Get<bool>("editor.wrap") &&
                service.Current.Get<int>(size) == 14 && service.Current.Get<string>("deviceLogging.mode") == "ask", "Invalid overrides");
            File.WriteAllText(user, "{broken");
            service = Load();
            Check(service.Diagnostics.Count == 1 && File.ReadAllText(user) == "{broken", "Preserve corrupt file");
            var draft = service.BeginEdit();
            draft.Set(size, 16);
            draft.Apply();
            Check(File.ReadAllText(Directory.GetFiles(Path.GetDirectoryName(user)!, "*.bak").Single()) == "{broken", "Recovery copy");
            Check(File.ReadAllText(defaults) == shipped, "Defaults changed");
            report.Add("Unknown override, invalid type, obsolete ID, malformed file recovery");
            CheckDefinitionAndLists(root.FullName);
            report.Add("Definition errors, choices, arrays, validation, draft isolation and stale saves");
            report.Add("PASS");
            return 0;
        }
        catch (Exception ex)
        {
            report.Add(ex.ToString());
            return 1;
        }
        finally
        {
            File.WriteAllLines(Path.Combine(Path.GetTempPath(), "Arctos.Options.Harness-" + Environment.ProcessId + ".log"), report);
            root.Delete(true);
        }
    }
}

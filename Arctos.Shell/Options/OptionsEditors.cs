using Arctos.Forms;
using Arctos.Forms.Wpf;
using Arctos.Options;
using System.Collections.Immutable;
using System.IO;
using System.Windows.Media;

namespace Arctos.Shell.Options;

internal static class OptionsEditors
{
    public static DataInputWrapperVM Create(OptionDefinition field, object value, Action<object> changed)
    {
        var label = field.Label;
        if (!field.Choices.IsEmpty)
        {
            var choices = field.Choices;
            if (choices.All(choice => choice.Key == choice.Value))
                return new InputStringComboVM(label, (string)value, choices.Select(choice => choice.Key),
                    selected =>
                    {
                        if (selected != null) changed(selected);
                    });
            return new InputObjectComboVM(label, choices.First(item => item.Key == (string)value),
                choices.Cast<object>(), "Value", item =>
                {
                    if (item is KeyValuePair<string, string> choice) changed(choice.Key);
                });
        }

        switch (field.Editor)
        {
            case "font":
                var fonts = Fonts.SystemFontFamilies.Select(family => family.Source)
                    .Append((string)value).Distinct().Order(StringComparer.CurrentCultureIgnoreCase);
                return new InputStringComboVM(label, (string)value, fonts, selected =>
                {
                    if (selected != null) changed(selected);
                });
            case "multiline":
                return new InputTextAreaVM(label, (string)value, text => changed(text ?? ""));
            case "folder":
                // FolderName is the editable draft. The stock picker displays just the leaf name.
                var path = (string)value;
                var folder = new InputFolderVM(label, new DirectoryInfo(path.Length == 0
                    ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) : path), _ => { })
                {
                    FolderName = path
                };
                folder.OnButtonClicked = _ =>
                {
                    var picker = new Microsoft.Win32.OpenFolderDialog { Title = label };
                    if (Directory.Exists(folder.FolderName)) picker.InitialDirectory = folder.FolderName;
                    if (picker.ShowDialog() == true)
                    {
                        folder.Value = new DirectoryInfo(picker.FolderName);
                        folder.FolderName = picker.FolderName;
                    }
                };
                folder.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(folder.FolderName)) changed(folder.FolderName);
                };
                return folder;
            case "color":
                if (!InputBrushFormat.TryParseColor((string)value, out var color, out var error))
                    throw new InvalidDataException($"{field.Path}: {error}");
                return new Forms.InputColorVM(label, color, selected => changed(InputBrushFormat.FormatColor(selected)));
        }

        return value switch
        {
            bool flag => new InputBoolVM(label, flag, selected => changed(selected)),
            int integer when field.Min != null || field.Max != null =>
                new InputIntRangeVM(label, new IntRangeInput
                {
                    Min = (int)(field.Min ?? int.MinValue),
                    Max = (int)(field.Max ?? int.MaxValue),
                    Value = integer
                }, range => changed(range!.Value)),
            int integer => new InputIntegerVM(label, integer, number => changed(number)),
            double number => new InputDoubleVM(label, number, updated => changed(updated)),
            string text => new InputStringVM(label, text, updated => changed(updated ?? "")),
            ImmutableArray<string> list => new InputStringListVM(label, list, null, items => changed(items ?? [])),
            _ => throw new InvalidDataException($"Unsupported value at {field.Path}.")
        };
    }
}

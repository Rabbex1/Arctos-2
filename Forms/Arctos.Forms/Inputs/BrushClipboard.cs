namespace Arctos.Forms;

/// <summary>Platform-independent brush interchange policy; never accesses the system clipboard.</summary>
public static class BrushClipboard
{
    public static bool TryCopy(InputBrushVM input, bool draft, out string text, out string error)
    {
        text = "";
        if (draft && !input.IsEditing) { error = "The brush editor is no longer open."; return false; }
        return TryCanonicalize(input, draft ? input.DraftValue : input.Value, out text, out error);
    }

    public static bool TryPaste(InputBrushVM input, string? text, bool draft, out string error)
    {
        if (input.IsReadOnly || !input.IsEnabled) { error = "This brush input is read-only or disabled."; return false; }
        if (draft != input.IsEditing)
        {
            error = draft ? "The brush editor is no longer open." : "Finish the open brush edit before pasting into the field.";
            return false;
        }
        // Validate completely before touching either the transaction or the value.
        if (!TryCanonicalize(input, text, out var canonical, out error)) return false;
        if (draft) { input.DraftValue = canonical; return true; }
        input.BeginEdit();
        input.DraftValue = canonical;
        if (input.CommitEdit()) return true;
        error = input.ValidationError.Length > 0 ? input.ValidationError : "The brush could not be committed.";
        input.CancelEdit();
        return false;
    }

    private static bool TryCanonicalize(InputBrushVM input, string? text, out string canonical, out string error)
    {
        canonical = "";
        // Empty/inherit is not a clipboard brush, even when clearing the input is allowed.
        if (!InputBrushFormat.TryParse(text, out var brush, out error)) return false;
        var validation = input.Validate(text);
        if (!validation.IsValid) { error = validation.FirstError ?? "This brush is not permitted."; return false; }
        string formatted;
        try { formatted = InputBrushFormat.Format(brush!); } // Preserve @Name, not its resolved brush.
        catch (FormatException ex) { error = $"The brush cannot be represented in canonical form: {ex.Message}"; return false; }
        validation = input.Validate(formatted); // Canonical rounding must not produce invalid geometry.
        if (!validation.IsValid) { error = validation.FirstError ?? "The canonical brush is invalid."; return false; }
        canonical = formatted;
        error = "";
        return true;
    }
}

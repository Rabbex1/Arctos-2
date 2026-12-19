using Xunit;

namespace Arctos.Forms.Tests;

public class BrushClipboardTests
{
    private static readonly InputBrushPaletteEntry[] Palette =
    [new("Surface", "#12345678"), new("Gradient", "linear(0,0,1,1;0:#FF000080;1:#0000FFFF)")];
    private static InputBrushVM Input(string value = "#FFFFFFFF", Action<string?>? changed = null,
        InputBrushKinds kinds = InputBrushKinds.All) => new("Brush", value, Palette, kinds, changed, allowClear: true);
    public static TheoryData<string> Brushes => new()
    {
        "#12345678",
        "linear(0.1,0.2,0.8,0.9;0:#FF000080;0.25:#00FF0040;1:#0000FFFF)",
        "radial(-1,2,3,4;0:#FFFFFFFF;0.375:#12345678;1:#00000000)",
        "angular(0.2,0.7,-90,240;0:#FF000080;0.5:#00FF0040;1:#0000FFFF)",
        "@Surface", "@Gradient"
    };

    [Theory, MemberData(nameof(Brushes))]
    public void CompactCopyPastePreservesCompleteCanonicalDescription(string brush)
    {
        var source = Input(brush);
        Assert.True(BrushClipboard.TryCopy(source, false, out var text, out _));
        Assert.Equal(brush, text);
        var commits = new List<string?>(); var target = Input(changed: commits.Add);
        Assert.True(BrushClipboard.TryPaste(target, text, false, out _));
        Assert.Equal(brush, target.Value);
        Assert.Equal(brush, Assert.Single(commits));
        Assert.False(target.IsEditing);
        Assert.True(BrushClipboard.TryPaste(target, text, false, out _));
        Assert.Single(commits); // Re-pasting an unchanged brush is not another change.
    }

    [Theory, MemberData(nameof(Brushes))]
    public void PickerPasteChangesOnlyDraftAndCancelRestoresOriginal(string brush)
    {
        var commits = new List<string?>(); var input = Input(changed: commits.Add);
        var model = new BrushEditingModel(input);
        Assert.True(model.TryPaste(brush, out _));
        Assert.Equal(brush, input.DraftValue);
        Assert.Equal("#FFFFFFFF", input.Value);
        Assert.Empty(commits);
        Assert.True(BrushClipboard.TryCopy(input, true, out var text, out _));
        Assert.Equal(brush, text);
        input.CancelEdit();
        Assert.Equal("#FFFFFFFF", input.Value);
        Assert.Equal(input.Value, input.DraftValue);
        Assert.Empty(commits);
    }

    [Theory, MemberData(nameof(Brushes))]
    public void PickerAcceptCommitsPastedBrushExactlyOnceAndSynchronizesControls(string brush)
    {
        var commits = new List<string?>(); var input = Input(changed: commits.Add);
        var model = new BrushEditingModel(input);
        model.Clear();
        Assert.True(model.TryPaste(brush, out _));
        Assert.False(model.IsClear);
        Assert.True(input.TryResolve(brush, out var resolved, out _));
        Assert.Equal(InputBrushFormat.Format(resolved!), InputBrushFormat.Format(model.Description()));
        Assert.True(model.Accept());
        Assert.Equal(brush, Assert.Single(commits));
        Assert.Equal(brush, input.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("#123456")]
    [InlineData("not a brush")]
    [InlineData("@Missing")]
    [InlineData("radial(0,0,-1,1;0:#FFFFFFFF;1:#000000FF)")]
    [InlineData("radial(0,0,0.00000001,1;0:#FFFFFFFF;1:#000000FF)")]
    [InlineData("linear(0,0,1,1;1:#FFFFFFFF;0:#000000FF)")]
    public void RejectedClipboardNeverChangesValueDraftOrEditingModel(string text)
    {
        var input = Input();
        Assert.False(BrushClipboard.TryPaste(input, text, false, out var error));
        Assert.NotEmpty(error); Assert.False(input.IsEditing);
        Assert.Equal("#FFFFFFFF", input.Value);
        var model = new BrushEditingModel(input);
        model.SwitchMode("Linear"); model.SetTool("Angle");
        var draft = input.DraftValue; var description = InputBrushFormat.Format(model.Description());
        Assert.False(model.TryPaste(text, out error));
        Assert.NotEmpty(error); Assert.True(input.IsEditing);
        Assert.Equal(draft, input.DraftValue);
        Assert.Equal(description, InputBrushFormat.Format(model.Description()));
        Assert.Equal("Angle", model.Tool);
        Assert.Equal("#FFFFFFFF", input.Value);
    }

    [Theory]
    [InlineData("linear(0,0,1,1;0:#FFFFFFFF;1:#000000FF)")]
    [InlineData("radial(0.5,0.5,1,1;0:#FFFFFFFF;1:#000000FF)")]
    [InlineData("angular(0.5,0.5,0,360;0:#FFFFFFFF;1:#000000FF)")]
    [InlineData("@Gradient")]
    public void DestinationRestrictionsApplyToLiteralAndResolvedNamedBrushes(string text)
    {
        var input = Input(kinds: InputBrushKinds.Named | InputBrushKinds.Solid);
        Assert.False(BrushClipboard.TryPaste(input, text, false, out var error));
        Assert.NotEmpty(error); Assert.Equal("#FFFFFFFF", input.Value);
        var model = new BrushEditingModel(input);
        Assert.False(model.TryPaste(text, out error));
        Assert.NotEmpty(error); Assert.Equal("#FFFFFFFF", input.DraftValue);
    }

    [Fact]
    public void NamedBrushesAreNotFlattenedToBypassRestrictions()
    {
        var input = Input(kinds: InputBrushKinds.Solid);
        Assert.False(BrushClipboard.TryPaste(input, "@Surface", false, out _));
        input = Input(); input.ReplacePalette([]);
        Assert.False(BrushClipboard.TryPaste(input, "@Surface", false, out _));
    }

    [Fact]
    public void InvalidOrClearedDraftCannotBeCopiedAndCopyNeverFallsBackToValue()
    {
        var input = Input(); input.BeginEdit(); input.DraftValue = "invalid";
        Assert.False(BrushClipboard.TryCopy(input, true, out var text, out var error));
        Assert.Empty(text); Assert.NotEmpty(error);
        Assert.True(BrushClipboard.TryCopy(input, false, out text, out _));
        Assert.Equal("#FFFFFFFF", text);
        input.DraftValue = "";
        Assert.False(BrushClipboard.TryCopy(input, true, out _, out _));
    }

    [Fact]
    public void ClipboardPasteChecksEditLifetimeReadOnlyAndDisabledState()
    {
        var input = Input();
        Assert.False(BrushClipboard.TryPaste(input, "#000000FF", true, out _));
        input.IsReadOnly = true;
        Assert.False(BrushClipboard.TryPaste(input, "#000000FF", false, out _));
        input.IsReadOnly = false; input.IsEnabled = false;
        Assert.False(BrushClipboard.TryPaste(input, "#000000FF", false, out _));
        input.IsEnabled = true;
        var model = new BrushEditingModel(input);
        Assert.False(BrushClipboard.TryPaste(input, "#000000FF", false, out _));
        input.CancelEdit();
        Assert.False(model.TryPaste("#000000FF", out _));
        Assert.Equal("#FFFFFFFF", input.Value);
    }

    [Fact]
    public void CopyCanonicalizesCaseWhitespaceAndKeepsAlpha()
    {
        Assert.True(BrushClipboard.TryCopy(Input("  #abcdef01  "), false, out var text, out _));
        Assert.Equal("#ABCDEF01", text);
    }
}

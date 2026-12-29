using SimplePhotoManager.Modules.Editing;
using Xunit;

namespace SimplePhotoManager.Tests.Editing;

/// <summary>
/// Tests of the undo and redo history.
/// </summary>
public class EditHistoryTests
{
    /// <summary>
    /// Makes an edit with a contrast value.
    /// </summary>
    /// <param name="contrast">The contrast.</param>
    /// <returns>The edit.</returns>
    private static PhotoEdit WithContrast(int contrast) =>
        PhotoEdit.Default with { Adjustments = AdjustmentSettings.Default with { Contrast = contrast } };

    /// <summary>
    /// Makes a history with 50 pushed edits whose contrast goes from 1 to 50.
    /// </summary>
    /// <returns>The history.</returns>
    private static EditHistory Pushed50()
    {
        var history = new EditHistory(PhotoEdit.Default);
        for (var i = 1; i <= 50; i++)
        {
            history.Push(WithContrast(i));
        }

        return history;
    }

    [Fact]
    public void test_TC_3_5_09_undo_50_steps()
    {
        var history = Pushed50();

        for (var i = 0; i < 50; i++)
        {
            history.Undo();
        }

        Assert.Equal(PhotoEdit.Default, history.Current);
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void test_TC_3_5_10_redo_50_steps()
    {
        var history = Pushed50();
        for (var i = 0; i < 50; i++)
        {
            history.Undo();
        }

        for (var i = 0; i < 50; i++)
        {
            history.Redo();
        }

        Assert.Equal(50, history.Current.Adjustments.Contrast);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void test_TC_3_5_11_same_push_ignored()
    {
        var history = new EditHistory(PhotoEdit.Default);

        history.Push(history.Current);

        Assert.False(history.CanUndo);
    }

    [Fact]
    public void test_TC_3_5_12_push_clears_redo()
    {
        var history = new EditHistory(PhotoEdit.Default);
        var a = WithContrast(10);
        var b = WithContrast(20);

        history.Push(a);
        history.Undo();
        history.Push(b);

        Assert.False(history.CanRedo);
        Assert.Equal(b, history.Current);
    }

    [Fact]
    public void test_TC_3_5_13_limit_100()
    {
        var history = new EditHistory(PhotoEdit.Default);
        for (var i = 1; i <= 150; i++)
        {
            history.Push(WithContrast(i));
        }

        var count = 0;
        while (history.CanUndo)
        {
            history.Undo();
            count++;
            Assert.True(count <= 1000, "Undo never ends.");
        }

        Assert.Equal(100, count);
    }
}

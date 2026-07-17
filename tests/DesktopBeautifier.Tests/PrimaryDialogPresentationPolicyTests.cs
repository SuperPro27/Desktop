using System.Threading;
using System.Windows.Controls;
using DesktopBeautifier.Services;
using DesktopBeautifier.Views;

namespace DesktopBeautifier.Tests;

public sealed class PrimaryDialogPresentationPolicyTests
{
    [Fact]
    public void CreateModalPlan_ActivatesAnchorAndDefersTextFocusUntilContentRendered()
    {
        var plan = PrimaryDialogPresentationPolicy.CreateModalPlan(selectAllInitialText: true);

        Assert.True(plan.ActivateAnchor);
        Assert.True(plan.ActivatePresentedWindowAfterContentRendered);
        Assert.True(plan.SelectAllInitialText);
        Assert.True(plan.CloseAnchorWhenPresentedWindowCloses);
    }

    [Fact]
    public void CreateModelessPlan_ActivatesWindowAndClosesItsAnchorWithTheWindow()
    {
        var plan = PrimaryDialogPresentationPolicy.CreateModelessPlan();

        Assert.True(plan.ActivateAnchor);
        Assert.True(plan.ActivatePresentedWindowAfterContentRendered);
        Assert.False(plan.SelectAllInitialText);
        Assert.True(plan.CloseAnchorWhenPresentedWindowCloses);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public void ShouldApplyInitialFocus_RequiresVisibleOpenWindow(
        bool isVisible,
        bool isClosed,
        bool expected)
    {
        Assert.Equal(expected, PrimaryDialogPresentationPolicy.ShouldApplyInitialFocus(isVisible, isClosed));
    }

    [Fact]
    public void RenameFenceWindow_InitialFocusSelectsTheWholeExistingTitle()
    {
        RunOnStaThread(() =>
        {
            var window = new RenameFenceWindow("常用");
            var titleBox = Assert.IsType<TextBox>(window.FindName("TitleBox"));

            window.ApplyInitialFocus(selectAllText: true);

            Assert.Equal(0, titleBox.SelectionStart);
            Assert.Equal(titleBox.Text.Length, titleBox.SelectionLength);
            window.Close();
        });
    }

    [Fact]
    public void RenameItemWindow_InitialFocusSelectsTheWholeExistingName()
    {
        RunOnStaThread(() =>
        {
            var window = new RenameItemWindow("Termius");
            var nameBox = Assert.IsType<TextBox>(window.FindName("NameBox"));

            window.ApplyInitialFocus(selectAllText: true);

            Assert.Equal(0, nameBox.SelectionStart);
            Assert.Equal(nameBox.Text.Length, nameBox.SelectionLength);
            window.Close();
        });
    }

    private static void RunOnStaThread(Action action)
    {
        Exception? exception = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception caught)
            {
                exception = caught;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (exception is not null)
        {
            throw exception;
        }
    }
}

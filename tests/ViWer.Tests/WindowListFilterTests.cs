using ViWer.Core.Services;
using Xunit;

namespace ViWer.Tests;

public sealed class WindowListFilterTests
{
    private const int OwnProcess = 42;

    [Fact]
    public void NormalWindow_IsAccepted()
    {
        Assert.True(WindowListFilter.Accept(Fakes.Window(), OwnProcess));
    }

    [Fact]
    public void OwnWindow_IsRejected()
    {
        Assert.False(WindowListFilter.Accept(Fakes.Window(processId: OwnProcess), OwnProcess));
    }

    [Fact]
    public void InvisibleWindow_IsRejected()
    {
        Assert.False(WindowListFilter.Accept(Fakes.Window(visible: false), OwnProcess));
    }

    [Fact]
    public void CloakedWindow_IsRejected()
    {
        Assert.False(WindowListFilter.Accept(Fakes.Window(cloaked: true), OwnProcess));
    }

    [Fact]
    public void EmptyTitle_IsRejected()
    {
        Assert.False(WindowListFilter.Accept(Fakes.Window(title: "   "), OwnProcess));
    }

    [Fact]
    public void ToolWindow_WithoutAppStyle_IsRejected()
    {
        Assert.False(WindowListFilter.Accept(Fakes.Window(tool: true), OwnProcess));
    }

    [Fact]
    public void ToolWindowWithAppStyle_IsAccepted()
    {
        Assert.True(WindowListFilter.Accept(Fakes.Window(tool: true, appWindow: true), OwnProcess));
    }

    [Theory]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Shell_SecondaryTrayWnd")]
    public void ShellSurfaces_AreRejected(string className)
    {
        Assert.False(WindowListFilter.Accept(Fakes.Window(className: className), OwnProcess));
    }

    [Fact]
    public void ZeroHandle_IsRejected()
    {
        Assert.False(WindowListFilter.Accept(Fakes.Window(handle: nint.Zero), OwnProcess));
    }
}

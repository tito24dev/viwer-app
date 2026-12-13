using System.Runtime.InteropServices;
using ViWer.Core.Interop;
using Xunit;

namespace ViWer.Tests;

public sealed class InputInteropTests
{
    /// <summary>Without MOUSEINPUT, INPUT is 32 bytes on x64 and every SendInput call fails.</summary>
    [Fact]
    public void InputStructMatchesTheWin32Size()
    {
        var inputType = typeof(InputInterop).Assembly.GetType("ViWer.Core.Interop.NativeMethods+INPUT");
        Assert.NotNull(inputType);

        var expected = IntPtr.Size == 8 ? 40 : 28;
        Assert.Equal(expected, Marshal.SizeOf(inputType!));
    }
}

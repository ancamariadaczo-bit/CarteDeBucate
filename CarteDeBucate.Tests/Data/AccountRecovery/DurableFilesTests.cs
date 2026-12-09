using System.Runtime.InteropServices;

public sealed class DurableFilesTests
{
    [Theory]
    [InlineData(Architecture.X64, 0x10000, 0x20000)]
    [InlineData(Architecture.Arm, 0x4000, 0x8000)]
    [InlineData(Architecture.Arm64, 0x4000, 0x8000)]
    public void LinuxOpenFlags_WhenSelected_ShouldMatchTheProcessAbi(
        Architecture architecture, int directory, int noFollow)
    {
        Assert.Equal((directory, noFollow), DurableFiles.LinuxOpenFlags(architecture));
    }
}

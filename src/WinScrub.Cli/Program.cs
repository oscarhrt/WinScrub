using System;

namespace WinScrub.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.WriteLine($"{Core.CoreInfo.ProductName} {Core.CoreInfo.Version} (skeleton)");
        return 0;
    }
}

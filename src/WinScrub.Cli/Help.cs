using System;
using System.Collections.Generic;
using System.Linq;
using WinScrub.Cli;

namespace WinScrub.Cli;

internal static class Help
{
    public static void WriteGeneral()
    {
        Console.WriteLine($"{Core.CoreInfo.ProductName} {Core.CoreInfo.Version} — safe Windows disk cleanup");
        Console.WriteLine();
        Console.WriteLine("Usage: cli.winscrub <command> [options]");
        Console.WriteLine();
        Console.WriteLine("Commands:");
        foreach (var command in CommandCatalog.All)
        {
            Console.WriteLine($"  {command.Name,-12} {command.Summary}");
        }

        Console.WriteLine();
        Console.WriteLine("Run 'cli.winscrub help <command>' for details on a single command.");
    }

    public static void WriteCommand(string name)
    {
        var command = CommandCatalog.Find(name);
        if (command is null)
        {
            Console.Error.WriteLine($"Unknown command '{name}'. Run 'cli.winscrub help' to see the available commands.");
            return;
        }

        Console.WriteLine($"{command.Name}: {command.Summary}");
        Console.WriteLine();
        Console.WriteLine("Options:");
        foreach (var option in command.Options)
        {
            var valueHint = option.TakesValue ? " <value>" : string.Empty;
            Console.WriteLine($"  --{option.Name}{valueHint}");
            if (option.Repeatable)
            {
                Console.WriteLine("      (may be specified multiple times)");
            }
        }
    }
}

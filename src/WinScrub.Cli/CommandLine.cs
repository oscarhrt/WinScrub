using System;
using System.Collections.Generic;

namespace WinScrub.Cli;

/// <summary>
/// Raised when the command line cannot be parsed or a value is not acceptable.
/// Maps to exit code 2.
/// </summary>
internal sealed class CliUsageException : Exception
{
    public CliUsageException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// Exit codes defined by the CLI contract in docs/architecture.md section 5.
/// </summary>
internal static class ExitCodes
{
    public const int Success = 0;
    public const int GeneralFailure = 1;
    public const int InvalidArguments = 2;
    public const int AdminRequired = 3;
    public const int UserCancelled = 4;
}

internal sealed class OptionSpec
{
    public OptionSpec(string name, bool takesValue, bool repeatable = false)
    {
        Name = name;
        TakesValue = takesValue;
        Repeatable = repeatable;
    }

    public string Name { get; }

    public bool TakesValue { get; }

    public bool Repeatable { get; }
}

internal sealed class CommandSpec
{
    public CommandSpec(string name, string summary, IReadOnlyList<OptionSpec> options)
    {
        Name = name;
        Summary = summary;
        Options = options;
    }

    public string Name { get; }

    public string Summary { get; }

    public IReadOnlyList<OptionSpec> Options { get; }

    public OptionSpec? FindOption(string name)
    {
        foreach (var option in Options)
        {
            if (string.Equals(option.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return option;
            }
        }

        return null;
    }
}

internal static class CommandCatalog
{
    private static readonly OptionSpec[] DriveAndSelectionOptions =
    {
        new OptionSpec("drive", takesValue: true, repeatable: true),
        new OptionSpec("items", takesValue: true, repeatable: true),
        new OptionSpec("safe", takesValue: false),
        new OptionSpec("all", takesValue: false),
        new OptionSpec("json", takesValue: false),
    };

    private static readonly CommandSpec[] Commands =
    {
        new CommandSpec("scan", "Scan selected drives and print item sizes", DriveAndSelectionOptions),
        new CommandSpec(
            "clean",
            "Clean selected items (requires --yes; without it prints a preview)",
            new[]
            {
                new OptionSpec("drive", takesValue: true, repeatable: true),
                new OptionSpec("items", takesValue: true, repeatable: true),
                new OptionSpec("safe", takesValue: false),
                new OptionSpec("all", takesValue: false),
                new OptionSpec("json", takesValue: false),
                new OptionSpec("yes", takesValue: false),
            }),
        new CommandSpec(
            "list-items",
            "List cleanup items from the manifest",
            new[] { new OptionSpec("json", takesValue: false) }),
        new CommandSpec(
            "history",
            "Show past clean runs",
            new[]
            {
                new OptionSpec("limit", takesValue: true),
                new OptionSpec("json", takesValue: false),
                new OptionSpec("export", takesValue: true),
            }),
        new CommandSpec(
            "config",
            "Read or change settings",
            new[] { new OptionSpec("json", takesValue: false) }),
        new CommandSpec(
            "update",
            "Check GitHub Releases for a newer version",
            new[] { new OptionSpec("json", takesValue: false) }),
        new CommandSpec(
            "version",
            "Print version and build information",
            new[] { new OptionSpec("json", takesValue: false) }),
        new CommandSpec(
            "help",
            "Show general or command-specific help",
            Array.Empty<OptionSpec>()),
    };

    public static CommandSpec? Find(string name)
    {
        foreach (var command in Commands)
        {
            if (string.Equals(command.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return command;
            }
        }

        return null;
    }

    public static IEnumerable<CommandSpec> All => Commands;
}

internal sealed class ParsedCommand
{
    public string Name { get; set; } = "";

    public bool HelpRequested { get; set; }

    public List<string> Positionals { get; } = new List<string>();

    public Dictionary<string, List<string>> Values { get; } = new Dictionary<string, List<string>>(StringComparer.Ordinal);

    public HashSet<string> Flags { get; } = new HashSet<string>(StringComparer.Ordinal);

    public bool HasFlag(string name) => Flags.Contains(name);

    public string? FirstValue(string name)
    {
        return Values.TryGetValue(name, out var list) && list.Count > 0 ? list[0] : null;
    }

    public List<string> ValuesFor(string name)
    {
        return Values.TryGetValue(name, out var list) ? new List<string>(list) : new List<string>();
    }
}

internal static class CommandLine
{
    public static ParsedCommand Parse(string[] args)
    {
        if (args is null)
        {
            throw new ArgumentNullException(nameof(args));
        }

        if (args.Length == 0)
        {
            return new ParsedCommand { Name = "" };
        }

        var first = args[0];
        if (IsHelpToken(first))
        {
            return new ParsedCommand { Name = "help", HelpRequested = true };
        }

        if (first.Length > 0 && first[0] == '-')
        {
            throw new CliUsageException($"Unknown option '{first}'. Run 'winscrub help' to see the available commands.");
        }

        var spec = CommandCatalog.Find(first);
        if (spec is null)
        {
            throw new CliUsageException($"Unknown command '{first}'. Run 'winscrub help' to see the available commands.");
        }

        var parsed = new ParsedCommand { Name = spec.Name };

        // --help anywhere after the command shows that command's help without
        // validating the remaining tokens.
        for (var i = 1; i < args.Length; i++)
        {
            if (IsHelpToken(args[i]))
            {
                parsed.HelpRequested = true;
                return parsed;
            }
        }

        for (var i = 1; i < args.Length; i++)
        {
            var token = args[i];

            if (token.StartsWith("--", StringComparison.Ordinal))
            {
                var body = token.Substring(2);
                string? inlineValue = null;
                var equals = body.IndexOf('=');
                if (equals >= 0)
                {
                    inlineValue = body.Substring(equals + 1);
                    body = body.Substring(0, equals);
                }

                var option = spec.FindOption(body);
                if (option is null)
                {
                    throw new CliUsageException($"Unknown option '--{body}' for command '{spec.Name}'.");
                }

                if (!option.TakesValue)
                {
                    if (inlineValue is not null)
                    {
                        throw new CliUsageException($"Option '--{option.Name}' does not take a value.");
                    }

                    parsed.Flags.Add(option.Name);
                    continue;
                }

                string value;
                if (inlineValue is not null)
                {
                    value = inlineValue;
                }
                else
                {
                    if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        throw new CliUsageException($"Option '--{option.Name}' requires a value.");
                    }

                    value = args[++i];
                }

                if (!option.Repeatable && parsed.Values.ContainsKey(option.Name))
                {
                    throw new CliUsageException($"Option '--{option.Name}' may be specified only once.");
                }

                if (!parsed.Values.TryGetValue(option.Name, out var list))
                {
                    list = new List<string>();
                    parsed.Values[option.Name] = list;
                }

                list.Add(value);
                continue;
            }

            if (token.Length > 1 && token[0] == '-')
            {
                throw new CliUsageException($"Unknown option '{token}' for command '{spec.Name}'.");
            }

            parsed.Positionals.Add(token);
        }

        return parsed;
    }

    private static bool IsHelpToken(string token)
    {
        return string.Equals(token, "--help", StringComparison.Ordinal)
            || string.Equals(token, "-h", StringComparison.Ordinal);
    }
}

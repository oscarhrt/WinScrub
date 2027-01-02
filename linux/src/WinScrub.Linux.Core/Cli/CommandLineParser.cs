namespace WinScrub.Linux.Core.Cli;

/// <summary>Parsed command line: command name, option values and positional arguments.</summary>
public sealed class ParsedCommand
{
    private readonly Dictionary<string, List<string>> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _flags = new(StringComparer.Ordinal);

    public string Command { get; set; } = string.Empty;

    public List<string> Positionals { get; } = [];

    public bool HasFlag(string name) => _flags.Contains(name);

    public IReadOnlyList<string> ValuesFor(string name) =>
        _values.TryGetValue(name, out var values) ? values : [];

    public string? FirstValue(string name) => ValuesFor(name).FirstOrDefault();

    public IEnumerable<string> UsedOptions => _values.Keys.Concat(_flags);

    public void AddFlag(string name) => _flags.Add(name);

    public void AddValue(string name, string value)
    {
        if (!_values.TryGetValue(name, out var list))
        {
            list = [];
            _values[name] = list;
        }

        list.Add(value);
    }
}

/// <summary>
/// Small, dependency-free command-line parser. The first positional argument is the
/// command; options are '--name value' or '--name=value', boolean options are flags.
/// Options may appear before or after the command. Unknown options and missing values are
/// rejected with CliUsageException (exit code 2).
/// </summary>
public static class CommandLineParser
{
    public sealed record OptionSpec(string Name, bool TakesValue, bool Repeatable);

    public static ParsedCommand Parse(
        IReadOnlyList<string> args,
        IReadOnlyCollection<OptionSpec> specs,
        IReadOnlyCollection<string>? commands = null)
    {
        var parsed = new ParsedCommand();
        var commandSet = commands is null ? null : new HashSet<string>(commands, StringComparer.Ordinal);
        var index = 0;

        while (index < args.Count)
        {
            var arg = args[index];
            index++;

            if (arg == "--")
            {
                while (index < args.Count)
                {
                    AddPositional(args[index++]);
                }

                break;
            }

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                var body = arg[2..];
                var equals = body.IndexOf('=');
                var name = equals >= 0 ? body[..equals] : body;
                var inlineValue = equals >= 0 ? body[(equals + 1)..] : null;

                var spec = specs.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.Ordinal));
                if (spec is null)
                {
                    throw new CliUsageException($"Unknown option '--{name}'.");
                }

                if (spec.TakesValue)
                {
                    string value;
                    if (inlineValue is not null)
                    {
                        value = inlineValue;
                    }
                    else if (index < args.Count)
                    {
                        value = args[index++];
                    }
                    else
                    {
                        throw new CliUsageException($"Option '--{name}' requires a value.");
                    }

                    if (value.Length == 0)
                    {
                        throw new CliUsageException($"Option '--{name}' requires a non-empty value.");
                    }

                    if (!spec.Repeatable && parsed.ValuesFor(name).Count > 0)
                    {
                        throw new CliUsageException($"Option '--{name}' may only be given once.");
                    }

                    parsed.AddValue(name, value);
                }
                else
                {
                    if (inlineValue is not null)
                    {
                        throw new CliUsageException($"Option '--{name}' does not take a value.");
                    }

                    parsed.AddFlag(name);
                }

                continue;
            }

            if (arg.StartsWith('-') && arg.Length > 1)
            {
                throw new CliUsageException($"Unknown option '{arg}'. Use '--help' for usage.");
            }

            AddPositional(arg);
        }

        return parsed;

        void AddPositional(string arg)
        {
            if (parsed.Command.Length == 0)
            {
                if (commandSet is not null && !commandSet.Contains(arg))
                {
                    throw new CliUsageException($"Unknown command '{arg}'. Run 'winscrub help' for the command list.");
                }

                parsed.Command = arg;
                return;
            }

            parsed.Positionals.Add(arg);
        }
    }
}

namespace WinScrub.Linux.Core.Cli;

/// <summary>Command help text. Each command supports '--help'.</summary>
public static class Help
{
    public static string General =>
        """
        WinScrub Linux CLI - safe, manifest-driven cleanup for Linux.

        Usage:
          winscrub <command> [options]

        Commands:
          scan        Show reclaimable space. Read-only; never deletes anything.
          clean       Clean the selected items. Requires --yes; without it only a preview is shown.
          list-items  List cleanup items with risk, handler and parameters.
          history     Show recent clean runs from history.jsonl.
          config      View or change settings (list | get <key> | set <key> <value> | reset).
          version     Show version information.
          help        Show help for a command: winscrub help [command]

        Options (scan, clean):
          --safe           Select every safe item (the default is the default-selected safe items).
          --all            Select every item, including caution and advanced items.
          --items <ids>    Comma-separated item ids; may be given more than once.
          --path <dir>     Only operate on files inside this directory (narrows the manifest roots).
          --json           Emit machine-readable JSON.

        Options (clean):
          --yes            Confirm cleaning. Without it, clean only lists what would be cleaned.
          --dry-run        Simulate the clean and report what would be removed; nothing is deleted.
          --accept-risky   Confirm caution/advanced items non-interactively (or type 'yes' at the prompt).

        Options (history):
          --limit <n>      Show the last n runs (default 10).

        Exit codes:
          0  success
          1  general failure (or some files failed)
          2  invalid arguments
          3  administrator/root required (root-only items were skipped)
          4  user cancelled

        Safety:
          WinScrub never calls sudo. Run it as root yourself when you want to clean
          root-only items (package caches, /var/log, journal). Deletion is permanent:
          there is no UAC, no restore point and no trash for cleaned files.

        Environment:
          HOME                  User home directory (required, absolute).
          XDG_CONFIG_HOME       Config base (default ~/.config); config lives in winscrub/.
          XDG_DATA_HOME         Data base (default ~/.local/share); history lives in winscrub/.
          XDG_STATE_HOME        State base (default ~/.local/state); logs live in winscrub/logs/.
          WINSCRUB_CONFIG_DIR   Overrides the whole config directory.
          WINSCRUB_DATA_DIR     Overrides the whole data directory.
          WINSCRUB_STATE_DIR    Overrides the whole state directory.
          WINSCRUB_MANIFEST     Load a manifest from a file instead of the built-in one
                                (advanced/testing; path safety checks still apply).
        """;

    public static string For(string command) => command switch
    {
        "scan" => Scan,
        "clean" => Clean,
        "list-items" => ListItems,
        "history" => History,
        "config" => Config,
        "version" => Version,
        "help" => General,
        _ => throw new Core.CliUsageException($"Unknown command '{command}'. Run 'winscrub help' for the command list."),
    };

    public static string Scan =>
        """
        Usage: winscrub scan [options]

        Scan the selected cleanup items and report how much space could be reclaimed.
        scan is read-only: it never deletes, moves or modifies a file.

        Options:
          --safe           Select safe items (default).
          --all            Select every item, including caution and advanced items.
          --items <ids>    Comma-separated item ids (e.g. --items user-cache,browser-cache).
          --path <dir>     Only report files inside this directory.
          --json           Emit JSON instead of a table.
          --help           Show this help.

        Items that require root are reported with status "requires-root" when the
        process is not root; their size may be incomplete.

        Exit codes: 0 success, 1 failure, 2 invalid arguments.

        Examples:
          winscrub scan
          winscrub scan --all --json
          winscrub scan --items developer-caches --path ~/.cache/pip
        """;

    public static string Clean =>
        """
        Usage: winscrub clean [--yes] [options]

        Clean the selected items. Cleaning is permanent: deleted files cannot be
        recovered. Without --yes, clean only prints what would be cleaned and exits.

        Options:
          --yes            Confirm cleaning. Required for any deletion.
          --dry-run        Simulate cleaning: report what would be removed and delete nothing.
          --accept-risky   Confirm caution/advanced items without a prompt (or type 'yes' at the prompt).
          --safe           Select safe items (default).
          --all            Select every item, including caution and advanced items.
          --items <ids>    Comma-separated item ids; may be given more than once.
          --path <dir>     Only clean files inside this directory.
          --json           Emit JSON instead of a table.
          --help           Show this help.

        Caution and advanced items are never selected by default. They require both an
        explicit selection (--items or --all) and an extra confirmation: --accept-risky,
        or typing 'yes' at the prompt when stdin is a terminal. Without --yes, clean only
        shows a preview and exits 0.

        WinScrub never calls sudo; root-only items are skipped with status
        "requires-root" unless you run the command as root yourself.

        Exit codes: 0 success, 1 some files failed, 2 invalid arguments,
        3 administrator/root required (root-only items were skipped), 4 user cancelled.

        Examples:
          winscrub clean
          winscrub clean --yes
          winscrub clean --yes --all --accept-risky --dry-run
          winscrub clean --yes --items trash,user-logs --accept-risky
          winscrub clean --yes --items package-cache --accept-risky --path /var/cache/apt/archives
        """;

    public static string ListItems =>
        """
        Usage: winscrub list-items [options]

        List every cleanup item from the built-in manifest.

        Options:
          --json     Emit JSON (id, title, description, risk, defaultSelected,
                     requiresAdmin, handler, exclusiveGroup, parameters).
          --help     Show this help.

        Risk levels:
          safe      Checked by default.
          caution   Off by default; review the description before selecting.
          advanced  High risk; explicit selection and confirmation required.
        """;

    public static string History =>
        """
        Usage: winscrub history [options]

        Show the most recent clean runs recorded in history.jsonl. Each line of the
        history file is one clean run, including every file path, its size, status
        and reason.

        Options:
          --limit <n>  Show the last n runs (default 10; must be a positive integer).
          --json       Emit JSON.
          --help       Show this help.

        History location: $XDG_DATA_HOME/winscrub/history.jsonl (default
        ~/.local/share/winscrub/history.jsonl).
        """;

    public static string Config =>
        """
        Usage: winscrub config [list | get <key> | set <key> <value> | reset]

        View or change WinScrub settings stored in config.json.

        Keys:
          logLevel             error, warning, info or debug (default info).
          logRetentionDays     0-3650 days; 0 disables pruning (default 30).
          historyRetentionRuns 0-100000 runs; 0 keeps all runs (default 0).

        Options:
          --json   Emit JSON (list and get).
          --help   Show this help.

        Config location: $XDG_CONFIG_HOME/winscrub/config.json (default
        ~/.config/winscrub/config.json).
        """;

    public static string Version =>
        """
        Usage: winscrub version [--json]

        Show the product name and version.
        """;
}

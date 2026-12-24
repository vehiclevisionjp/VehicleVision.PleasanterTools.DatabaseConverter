using VehicleVision.PleasanterTools.Core.Cli;

namespace VehicleVision.PleasanterTools.DatabaseConverter.Core.CommandLine;

/// <summary>製品群で共通の書式と補完のための定義（実際の解析は <see cref="ArgumentParser"/>）。</summary>
internal static class CommonSyntax
{
    private static readonly string[] DbmsValues = ["sqlserver", "postgresql", "mysql"];

    public static ToolSpec Tool(string version) => new(
        "database-converter",
        "Converts a Pleasanter database between SQL Server, PostgreSQL and MySQL.",
        version,
        [
            new CommandSpec("convert", "Copy the data into an empty target database.",
            [
                Value("from", "Source DBMS.") with { Values = DbmsValues },
                Value("to", "Target DBMS.") with { Values = DbmsValues },
                Value("source-connection-env", "Environment variable holding the source connection string."),
                File("source-connection-file", "File holding the source connection string."),
                Flag("source-connection-stdin", "Read the source connection string from standard input."),
                Value("target-connection-env", "Environment variable holding the target connection string."),
                File("target-connection-file", "File holding the target connection string."),
                Flag("target-connection-stdin", "Read the target connection string from standard input."),
                Flag("dry-run", "Show what would be copied; write nothing."),
                Flag("resume", "Skip tables recorded as completed."),
                Value("tables", "Copy only these tables."),
                Value("exclude-tables", "Do not copy these tables."),
                Value("batch-size", "Rows per batch."),
                Value("max-batch-bytes", "Flush a batch at about this size."),
                Value("command-timeout", "Per-command timeout in seconds."),
                Flag("disable-constraints", "Disable foreign keys on the target while copying."),
                Flag("cleanup-progress", "Drop the progress table after a fully successful run."),
            ]),
        ]);

    private static OptionSpec Flag(string name, string description) => new() { Name = name, Description = description };

    private static OptionSpec Value(string name, string description) =>
        new() { Name = name, Description = description, Kind = OptionKind.Value };

    private static OptionSpec File(string name, string description) =>
        Value(name, description) with { ValueCompletion = OptionValueCompletion.File };
}

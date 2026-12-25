using VehicleVision.PleasanterTools.Core.Cli;

namespace VehicleVision.PleasanterTools.DatabaseConverter.Core.CommandLine;

/// <summary>コマンドとオプションの定義。解析・ヘルプ・補完は、ここから Core.Cli が作る。</summary>
internal static class CommonSyntax
{
    public const string ConvertName = "convert";

    private static readonly string[] DbmsValues = ["sqlserver", "postgresql", "mysql"];

    public static ToolSpec Tool(string version) => new(
        "database-converter",
        "Converts a Pleasanter database between SQL Server, PostgreSQL and MySQL.",
        version,
        [
            new CommandSpec(
                ConvertName,
                "Copy into an EMPTY target created by CodeDefiner. The source is only read. Back up both.",
            [
                Value("from", "dbms", "Source DBMS: sqlserver, postgresql or mysql.") with { Required = true, Values = DbmsValues },
                Value("to", "dbms", "Target DBMS (must differ from --from).") with { Required = true, Values = DbmsValues },
                Value("source-connection-env", "NAME", $"Environment variable holding the source connection string (default: {ConvertCommand.DefaultSourceEnvironmentVariable})."),
                File("source-connection-file", "File whose first non-empty line is the source connection string."),
                Flag("source-connection-stdin", "Read the source connection string from standard input."),
                Value("target-connection-env", "NAME", $"Environment variable holding the target connection string (default: {ConvertCommand.DefaultTargetEnvironmentVariable})."),
                File("target-connection-file", "File whose first non-empty line is the target connection string."),
                Flag("target-connection-stdin", "Read the target connection string from standard input (only one side)."),
                Flag("dry-run", "Show what would be copied; write nothing."),
                Flag("resume", "Skip tables recorded as completed; reload unfinished tables from the start."),
                Value("tables", "A,B", "Copy only these tables."),
                Value("exclude-tables", "A,B", "Do not copy these tables."),
                Value("batch-size", "N", "Rows per batch (default: 1000, 1-100000)."),
                Value("max-batch-bytes", "N", "Also flush a batch at about N bytes (default: 4194304)."),
                Value("command-timeout", "SECONDS", "Per-command timeout (default: 600; 0 = no limit)."),
                Flag("disable-constraints", "Disable foreign keys on the target while copying."),
                Flag("cleanup-progress", "Drop the progress table (__DatabaseConverterProgress) after a fully successful run."),
            ]),
            CompletionCommand.Spec,
        ],
        [StandardOptions.Json]);

    private static OptionSpec Flag(string name, string description) => new() { Name = name, Description = description };

    private static OptionSpec Value(string name, string valueName, string description) =>
        new() { Name = name, Description = description, Kind = OptionKind.Value, ValueName = valueName };

    private static OptionSpec File(string name, string description) =>
        Value(name, "PATH", description) with { ValueCompletion = OptionValueCompletion.File };
}

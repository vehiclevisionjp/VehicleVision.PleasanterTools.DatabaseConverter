using VehicleVision.PleasanterTools.Core.Cli;
using VehicleVision.PleasanterTools.DatabaseConverter.Core.Engine;
using CliParseOutcome = VehicleVision.PleasanterTools.Core.Cli.ParseOutcome;

namespace VehicleVision.PleasanterTools.DatabaseConverter.Core.CommandLine;

/// <summary>接続文字列の受け取り方。パスワードを引数へ直書きさせないため、環境変数・ファイル・標準入力だけ。</summary>
public enum ConnectionSourceKind
{
    Environment,
    File,
    Stdin,
}

/// <summary>接続文字列の出どころ。</summary>
/// <param name="Kind">受け取り方。</param>
/// <param name="Value">環境変数名、またはファイルのパス。標準入力のときは <see langword="null"/>。</param>
public sealed record ConnectionSpec(ConnectionSourceKind Kind, string? Value);

/// <summary><c>convert</c> コマンドの指定。</summary>
public sealed class ConvertCommand
{
    public const string DefaultSourceEnvironmentVariable = "DATABASE_CONVERTER_SOURCE_CONNECTION";

    public const string DefaultTargetEnvironmentVariable = "DATABASE_CONVERTER_TARGET_CONNECTION";

    public required Dbms From { get; init; }

    public required Dbms To { get; init; }

    public required ConnectionSpec SourceConnection { get; init; }

    public required ConnectionSpec TargetConnection { get; init; }

    public bool DryRun { get; init; }

    public bool Resume { get; init; }

    public bool DisableConstraints { get; init; }

    public bool CleanupProgress { get; init; }

    public int BatchSize { get; init; } = RunOptions.DefaultBatchSize;

    public long MaxBatchBytes { get; init; } = RunOptions.DefaultMaxBatchBytes;

    public int CommandTimeoutSeconds { get; init; } = 600;

    public IReadOnlyList<string> Tables { get; init; } = [];

    public IReadOnlyList<string> ExcludeTables { get; init; } = [];
}

/// <summary>解析の結果の種類。</summary>
public enum ParseOutcomeKind
{
    Run,
    Help,
    Version,
    Error,
}

/// <summary>引数の解析結果。</summary>
public sealed class ParseOutcome
{
    private ParseOutcome(ParseOutcomeKind kind, ConvertCommand? command, string? error)
    {
        Kind = kind;
        Command = command;
        Error = error;
    }

    public ParseOutcomeKind Kind { get; }

    public ConvertCommand? Command { get; }

    /// <summary>引数のエラー（英語）。</summary>
    public string? Error { get; }

    public static ParseOutcome Run(ConvertCommand command) => new(ParseOutcomeKind.Run, command, null);

    public static ParseOutcome Help() => new(ParseOutcomeKind.Help, null, null);

    public static ParseOutcome Version() => new(ParseOutcomeKind.Version, null, null);

    public static ParseOutcome Fail(string error) => new(ParseOutcomeKind.Error, null, error);
}

/// <summary>引数の解析。書式の解釈は Core.Cli、このツール固有の検査はここで行う。</summary>
public static class ArgumentParser
{
    /// <summary>先頭の <c>version</c>（互換の語）を <c>--version</c> にする。</summary>
    internal static string[] Normalize(IReadOnlyList<string> args) =>
        args.Count > 0 && args[0].Equals("version", StringComparison.OrdinalIgnoreCase)
            ? ["--version", .. args.Skip(1)]
            : [.. args];

    /// <summary><c>convert</c> の引数を解析する（実行はしない）。</summary>
    public static ParseOutcome Parse(IReadOnlyList<string> args)
    {
        var parsed = CommandLineParser.Parse(CommonSyntax.Tool("0.0.0"), Normalize(args), _ => null);
        switch (parsed.Outcome)
        {
            case CliParseOutcome.Help:
                return ParseOutcome.Help();
            case CliParseOutcome.Version:
                return ParseOutcome.Version();
            case CliParseOutcome.Run when parsed.CommandName == CommonSyntax.ConvertName:
                try
                {
                    return ParseOutcome.Run(FromOptions(parsed.Options));
                }
                catch (UsageException ex)
                {
                    return ParseOutcome.Fail(ex.Message);
                }

            default:
                return ParseOutcome.Fail(parsed.Text ?? "Not a convert command.");
        }
    }

    /// <summary>解析済みのオプションから、<c>convert</c> の指定を作る。</summary>
    /// <exception cref="UsageException">指定に誤りがある。</exception>
    internal static ConvertCommand FromOptions(ParsedOptions options)
    {
        var from = ReadDbms(options, "from");
        var to = ReadDbms(options, "to");
        if (from == to)
        {
            throw new UsageException($"The source and target DBMS must differ (both are {from.ToDisplayName()}); this tool converts between different DBMSs.");
        }

        var source = ReadConnection(options, "source", ConvertCommand.DefaultSourceEnvironmentVariable);
        var target = ReadConnection(options, "target", ConvertCommand.DefaultTargetEnvironmentVariable);
        if (source.Kind == ConnectionSourceKind.Stdin && target.Kind == ConnectionSourceKind.Stdin)
        {
            throw new UsageException("Only one of the source and target connection strings can be read from standard input.");
        }

        return new ConvertCommand
        {
            From = from,
            To = to,
            SourceConnection = source,
            TargetConnection = target,
            DryRun = options.Flag("dry-run"),
            Resume = options.Flag("resume"),
            DisableConstraints = options.Flag("disable-constraints"),
            CleanupProgress = options.Flag("cleanup-progress"),
            BatchSize = options.Int32("batch-size", 1, 100_000, RunOptions.DefaultBatchSize),
            MaxBatchBytes = options.Int32("max-batch-bytes", 1024, 1_073_741_824, (int)RunOptions.DefaultMaxBatchBytes),
            CommandTimeoutSeconds = options.Int32("command-timeout", 0, 86_400, 600),
            Tables = ReadTables(options, "tables"),
            ExcludeTables = ReadTables(options, "exclude-tables"),
        };
    }

    private static Dbms ReadDbms(ParsedOptions options, string name) =>
        DbmsNames.TryParse(options.Value(name) ?? string.Empty, out var dbms)
            ? dbms
            : throw new UsageException($"Unknown DBMS for --{name} (use sqlserver, postgresql or mysql).");

    private static ConnectionSpec ReadConnection(ParsedOptions options, string side, string defaultEnvironmentVariable)
    {
        var envName = $"{side}-connection-env";
        var fileName = $"{side}-connection-file";
        var stdinName = $"{side}-connection-stdin";
        options.EnsureAtMostOne(envName, fileName, stdinName);
        if (options.Has(envName))
        {
            var env = options.Value(envName);
            return string.IsNullOrWhiteSpace(env)
                ? throw new UsageException($"Option --{envName} requires an environment variable name.")
                : new ConnectionSpec(ConnectionSourceKind.Environment, env);
        }

        if (options.Has(fileName))
        {
            var file = options.Value(fileName);
            return string.IsNullOrWhiteSpace(file)
                ? throw new UsageException($"Option --{fileName} requires a file path.")
                : new ConnectionSpec(ConnectionSourceKind.File, file);
        }

        return options.Flag(stdinName)
            ? new ConnectionSpec(ConnectionSourceKind.Stdin, null)
            : new ConnectionSpec(ConnectionSourceKind.Environment, defaultEnvironmentVariable);
    }

    private static IReadOnlyList<string> ReadTables(ParsedOptions options, string name)
    {
        if (!options.Has(name))
        {
            return [];
        }

        var items = options.List(name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return items.Count > 0
            ? items
            : throw new UsageException($"Option --{name} requires a comma-separated list of table names.");
    }
}

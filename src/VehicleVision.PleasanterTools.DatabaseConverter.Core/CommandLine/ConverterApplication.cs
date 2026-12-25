using VehicleVision.PleasanterTools.Core.Cli;
using VehicleVision.PleasanterTools.Core.Contracts;
using VehicleVision.PleasanterTools.DatabaseConverter.Core.Databases;
using VehicleVision.PleasanterTools.DatabaseConverter.Core.Engine;
using VehicleVision.PleasanterTools.DatabaseConverter.Core.Planning;

namespace VehicleVision.PleasanterTools.DatabaseConverter.Core.CommandLine;

/// <summary>
/// コマンドラインの本体。入出力・環境変数・DB の接続を差し替えられるので、DB なしでテストできる。
/// コンソールへ出す文字列は英語（Azure の Kudu の Debug console で日本語が化けるため）。
/// </summary>
public sealed class ConverterApplication
{
    private readonly IDatabaseOpener _opener;
    private readonly TextReader _stdin;
    private readonly TextWriter _stdout;
    private readonly TextWriter _stderr;
    private readonly Func<string, string?> _getEnvironmentVariable;
    private readonly string _version;

    public ConverterApplication(
        IDatabaseOpener opener,
        TextReader stdin,
        TextWriter stdout,
        TextWriter stderr,
        Func<string, string?> getEnvironmentVariable,
        string version)
    {
        _opener = opener;
        _stdin = stdin;
        _stdout = stdout;
        _stderr = stderr;
        _getEnvironmentVariable = getEnvironmentVariable;
        _version = version;
    }

    /// <summary>差し替えた入出力で実行して、終了コードを返す。</summary>
    public Task<int> RunAsync(IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        var tool = CommonSyntax.Tool(_version);
        return CliApplication.RunAsync(
            tool, Handlers(tool), ArgumentParser.Normalize(args), _stdout, _stderr, _stdin, _getEnvironmentVariable, cancellationToken);
    }

    /// <summary>実際のコンソール・環境変数・Ctrl+C で実行する（コンストラクターで渡した入出力は使わない）。</summary>
    public Task<int> RunWithConsoleAsync(IReadOnlyList<string> args)
    {
        var tool = CommonSyntax.Tool(_version);
        return CliApplication.RunWithConsoleAsync(tool, Handlers(tool), ArgumentParser.Normalize(args));
    }

    private Dictionary<string, CommandHandler> Handlers(ToolSpec tool) => new(StringComparer.Ordinal)
    {
        [CommonSyntax.ConvertName] = ConvertAsync,
        [CompletionCommand.Name] = CompletionCommand.CreateHandler(tool),
    };

    private async Task<int> ConvertAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var command = ArgumentParser.FromOptions(context.Options);
        var json = context.Options.Flag(StandardOptions.JsonName);
        var log = new ConsoleConversionLog(context.Output, json);

        var sourceText = ResolveConnectionString(context, command.SourceConnection, "source");
        var targetText = ResolveConnectionString(context, command.TargetConnection, "target");
        SecretRedactor.RegisterConnectionString(sourceText);
        SecretRedactor.RegisterConnectionString(targetText);

        var errors = new List<CliIssue>();
        var report = await RunConversionAsync(command, sourceText, targetText, log, errors, cancellationToken).ConfigureAwait(false);

        var exitCode = cancellationToken.IsCancellationRequested
            ? ExitCodeValues.Interrupted
            : report?.ExitCode ?? ExitCodeValues.Failure;
        if (json)
        {
            WriteJson(context.Output, command, report, errors, exitCode);
        }

        return exitCode;
    }

    // 開始できなかった・途中で抜けたときは null を返し、理由を errors へ入れる
    private async Task<ConversionReport?> RunConversionAsync(
        ConvertCommand command,
        string sourceText,
        string targetText,
        ConsoleConversionLog log,
        List<CliIssue> errors,
        CancellationToken cancellationToken)
    {
        ConversionReport? Fail(string code, string message)
        {
            log.Error(message);
            errors.Add(new CliIssue(code, SecretRedactor.Redact(message)));
            return null;
        }

        log.Info($"Converting {command.From.ToDisplayName()} -> {command.To.ToDisplayName()}{(command.DryRun ? " (dry-run: nothing will be written)" : string.Empty)}");

        ISourceDatabase? source = null;
        ITargetDatabase? target = null;
        try
        {
            try
            {
                source = await _opener.OpenSourceAsync(command.From, sourceText, command.CommandTimeoutSeconds, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Fail("SourceOpenFailed", $"Could not open the source database: {ConversionEngine.Describe(ex)}");
            }

            try
            {
                target = await _opener.OpenTargetAsync(command.To, targetText, command.CommandTimeoutSeconds, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Fail("TargetOpenFailed", $"Could not open the target database: {ConversionEngine.Describe(ex)}");
            }

            Schema.SchemaInfo sourceSchema;
            Schema.SchemaInfo targetSchema;
            try
            {
                sourceSchema = await source.ReadSchemaAsync(cancellationToken).ConfigureAwait(false);
                targetSchema = await target.ReadSchemaAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Fail("SchemaReadFailed", $"Could not read the database schema: {ConversionEngine.Describe(ex)}");
            }

            foreach (var (side, dbms, schema) in new[] { ("source", command.From, sourceSchema), ("target", command.To, targetSchema) })
            {
                if (schema.Tables.Count == 0)
                {
                    var hint = dbms == Dbms.PostgreSql
                        ? " Pleasanter on PostgreSQL keeps its tables in a schema named after the service; add 'Search Path=<service name>' to the connection string."
                        : string.Empty;
                    return Fail("NoTablesFound", $"No tables were found in the current schema of the {side} database.{hint}");
                }
            }

            var plan = ConversionPlanner.Plan(sourceSchema, targetSchema, new PlanOptions
            {
                Tables = command.Tables,
                ExcludeTables = command.ExcludeTables,
                DisableConstraints = command.DisableConstraints,
            });
            log.Info($"Source tables: {sourceSchema.Tables.Count}, target tables: {targetSchema.Tables.Count}, tables to process: {plan.Tables.Count}");

            var engine = new ConversionEngine(source, target, log);
            var report = await engine.RunAsync(
                plan,
                new RunOptions
                {
                    DryRun = command.DryRun,
                    Resume = command.Resume,
                    BatchSize = command.BatchSize,
                    MaxBatchBytes = command.MaxBatchBytes,
                    DisableConstraints = command.DisableConstraints,
                    CleanupProgress = command.CleanupProgress,
                },
                cancellationToken).ConfigureAwait(false);
            report.WriteSummary(log);
            return report;
        }
        catch (OperationCanceledException)
        {
            return Fail("Interrupted", "Interrupted.");
        }
        finally
        {
            if (target is not null)
            {
                await target.DisposeAsync().ConfigureAwait(false);
            }

            if (source is not null)
            {
                await source.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private static void WriteJson(
        CliOutput output,
        ConvertCommand command,
        ConversionReport? report,
        List<CliIssue> errors,
        int exitCode)
    {
        var warnings = new List<CliIssue>();
        var tables = report?.Tables ?? [];
        if (report is not null)
        {
            errors.AddRange(report.Errors.Select(e => Issue("ConversionError", e)));
            warnings.AddRange(report.Warnings.Select(w => Issue("ConversionWarning", w)));
            foreach (var table in tables)
            {
                var path = $"tables.{table.Name}";
                errors.AddRange(table.Errors.Select(e => Issue("TableError", e, path)));
                errors.AddRange(table.Failures.Select(f => Issue(
                    "RowError", $"{f.Location}{(f.Column is null ? string.Empty : $" column '{f.Column}':")} {f.Message}", path)));
                warnings.AddRange(table.Warnings.Select(w => Issue("TableWarning", w, path)));
            }

            if (report.Cancelled)
            {
                errors.Add(Issue("Interrupted", "The run was interrupted before it finished."));
            }
        }

        output.WriteJson(CommonSyntax.ConvertName, exitCode == ExitCodeValues.Success, exitCode, errors, warnings, writer =>
        {
            writer.WriteString("from", command.From.ToCliName());
            writer.WriteString("to", command.To.ToCliName());
            writer.WriteBoolean("dryRun", command.DryRun);
            writer.WriteStartObject("tableCounts");
            writer.WriteNumber("total", tables.Count);
            writer.WriteNumber("copied", Count(TableStatus.Copied));
            writer.WriteNumber("skipped", Count(TableStatus.Skipped));
            writer.WriteNumber("failed", Count(TableStatus.Failed));
            writer.WriteNumber("notRun", Count(TableStatus.NotRun));
            writer.WriteNumber("dryRun", Count(TableStatus.DryRun));
            writer.WriteEndObject();
            writer.WriteNumber("copiedRows", tables.Sum(t => t.CopiedRows));
            writer.WriteNumber("failedRows", tables.Sum(t => t.FailedRows));
            writer.WriteStartArray("tables");
            foreach (var table in tables)
            {
                writer.WriteStartObject();
                writer.WriteString("name", table.Name);
                writer.WriteString("status", table.Status.ToString());
                writer.WriteNumber("sourceRows", table.SourceRows);
                writer.WriteNumber("copiedRows", table.CopiedRows);
                writer.WriteNumber("failedRows", table.FailedRows);
                writer.WriteNumber("roundedValues", table.RoundedValues);
                writer.WriteBoolean("verified", table.Verified);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });

        int Count(TableStatus status) => tables.Count(t => t.Status == status);

        static CliIssue Issue(string code, string message, string? path = null) =>
            new(code, SecretRedactor.Redact(message), path);
    }

    private static string ResolveConnectionString(CommandContext context, ConnectionSpec spec, string side)
    {
        string? text;
        switch (spec.Kind)
        {
            case ConnectionSourceKind.Environment:
                text = context.GetEnvironmentVariable(spec.Value!);
                if (string.IsNullOrWhiteSpace(text))
                {
                    throw new UsageException($"The environment variable '{spec.Value}' holding the {side} connection string is not set or is empty.");
                }

                return text.Trim();
            case ConnectionSourceKind.File:
                try
                {
                    text = File.ReadLines(spec.Value!).FirstOrDefault(line => !string.IsNullOrWhiteSpace(line));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    throw new UsageException($"Could not read the {side} connection string file '{spec.Value}' ({ex.GetType().Name}).");
                }

                return string.IsNullOrWhiteSpace(text)
                    ? throw new UsageException($"The {side} connection string file '{spec.Value}' is empty.")
                    : text.Trim();
            default:
                string? line;
                do
                {
                    line = context.Input.ReadLine();
                }
                while (line is not null && string.IsNullOrWhiteSpace(line));
                return line?.Trim()
                    ?? throw new UsageException($"No {side} connection string was given on standard input.");
        }
    }
}

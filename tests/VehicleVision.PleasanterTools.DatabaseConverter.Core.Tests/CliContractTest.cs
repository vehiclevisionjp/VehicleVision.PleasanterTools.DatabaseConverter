using VehicleVision.PleasanterTools.Core.Cli.Testing;
using VehicleVision.PleasanterTools.DatabaseConverter.Core.CommandLine;
using VehicleVision.PleasanterTools.DatabaseConverter.Core.Databases;
using VehicleVision.PleasanterTools.DatabaseConverter.Core.Engine;

namespace VehicleVision.PleasanterTools.DatabaseConverter.Core.Tests;

/// <summary>CLI の共通仕様の契約テスト（Core.Cli.Testing）。</summary>
[Collection("SecretRedactor")]
public sealed class CliContractTest : CliContractTests
{
    private const string Secret = "ContractSecret1";

    private static readonly string[] Convert = ["convert", "--from", "sqlserver", "--to", "postgresql"];

    private static readonly Dictionary<string, string> Connections = new()
    {
        ["DATABASE_CONVERTER_SOURCE_CONNECTION"] = $"Server=src;Password={Secret}",
        ["DATABASE_CONVERTER_TARGET_CONNECTION"] = $"Host=dst;Password={Secret}",
    };

    protected override CliContract CreateContract() => new()
    {
        Name = "database-converter",
        Tool = CommonSyntax.Tool("1.2.3"),
        Run = (args, stdout, stderr, input, getEnvironmentVariable, cancellationToken) =>
            new ConverterApplication(new Opener(), input, stdout, stderr, getEnvironmentVariable, "1.2.3")
                .RunAsync(args, cancellationToken),
        Scenarios =
        [
            new CliScenario
            {
                Name = "success",
                Command = "convert",
                Args = Convert,
                Environment = Connections,
                Outcome = CliOutcome.Success,
                RequiresOkLine = true,
                Secrets = [Secret],
            },
            new CliScenario
            {
                Name = "success json",
                Command = "convert",
                Args = [.. Convert, "--json"],
                Environment = Connections,
                Outcome = CliOutcome.Success,
                Json = CliJsonKind.Result,
                Secrets = [Secret],
            },
            new CliScenario
            {
                Name = "unknown table",
                Command = "convert",
                Args = [.. Convert, "--tables", "None", "--json"],
                Environment = Connections,
                Outcome = CliOutcome.Failed,
                Json = CliJsonKind.Result,
                RequiresErrorLine = true,
                Secrets = [Secret],
            },
            new CliScenario
            {
                Name = "missing connection",
                Command = "convert",
                Args = Convert,
                Outcome = CliOutcome.UsageError,
                RequiresErrorLine = true,
            },
        ],
        ArgumentForms =
        [
            new CliArgumentForms
            {
                Name = "convert",
                Environment = Connections,
                Forms =
                [
                    ["convert", "--from", "sqlserver", "--to", "postgresql", "--dry-run"],
                    ["convert", "-from:sqlserver", "/to=postgresql", "-DRY-RUN"],
                    ["convert", "/From=sqlserver", "--To:postgresql", "/dry-run"],
                ],
            },
        ],
    };

    private sealed class Opener : IDatabaseOpener
    {
        private static InMemoryDatabase Database(Dbms dbms) =>
            new InMemoryDatabase(dbms).Add(T.Table("Items", [T.Col("Id", T.BigInt, nullable: false)], pk: ["Id"]));

        public Task<ISourceDatabase> OpenSourceAsync(Dbms dbms, string connectionString, int commandTimeoutSeconds, CancellationToken cancellationToken)
        {
            var database = Database(dbms);
            database.Add(T.Table("Items", [T.Col("Id", T.BigInt, nullable: false)], pk: ["Id"]), new object?[] { 1L });
            return Task.FromResult<ISourceDatabase>(database);
        }

        public Task<ITargetDatabase> OpenTargetAsync(Dbms dbms, string connectionString, int commandTimeoutSeconds, CancellationToken cancellationToken)
            => Task.FromResult<ITargetDatabase>(Database(dbms));
    }
}

using VehicleVision.PleasanterTools.Core.Cli;

namespace VehicleVision.PleasanterTools.DatabaseConverter.Core.CommandLine;

/// <summary>
/// 製品群で共通の書式（<c>--名前</c>・<c>-名前</c>・<c>/名前</c>、<c>名前=値</c>・<c>名前:値</c>、大文字小文字を区別しない、<c>-?</c>）を、
/// このツールの解析の前段に足す。今の解析が受け付ける引数はそのまま返すので、既存の呼び出しの動きは変わらない。
/// </summary>
internal static class CliCompat
{
    /// <summary>引数を、今の解析が受け付ける形にする。</summary>
    /// <param name="tool">ツールの定義。</param>
    /// <param name="args">引数。</param>
    /// <param name="isAccepted">今の解析がそのまま受け付けるか。</param>
    /// <param name="canonical">オプションの、今の解析での綴り。</param>
    /// <param name="help">ヘルプを出す引数。</param>
    /// <param name="version">版を出す引数。</param>
    /// <returns>今の解析へ渡す引数。共通の書式でも解釈できないときは、元の引数（今の誤りの文言のままにする）。</returns>
    public static string[] Normalize(
        ToolSpec tool,
        string[] args,
        Func<string[], bool> isAccepted,
        Func<OptionSpec, string> canonical,
        string[] help,
        string[] version)
    {
        if (args.Length == 0 || isAccepted(args))
        {
            return args;
        }

        // 環境変数は読ませない（指定された引数だけを組み立て直す）
        var parsed = CommandLineParser.Parse(tool, args, _ => null);
        switch (parsed.Outcome)
        {
            case VehicleVision.PleasanterTools.Core.Cli.ParseOutcome.Help:
                return help;
            case VehicleVision.PleasanterTools.Core.Cli.ParseOutcome.Version:
                return version;
            case VehicleVision.PleasanterTools.Core.Cli.ParseOutcome.Run:
                break;
            default:
                return args;
        }

        var command = tool.Commands.First(c => c.Name == parsed.CommandName);
        var result = new List<string> { command.Name };
        foreach (var option in command.Options)
        {
            if (option.Kind == OptionKind.Flag)
            {
                if (parsed.Options.Flag(option.Name))
                {
                    result.Add(canonical(option));
                }
            }
            else if (parsed.Options.Value(option.Name) is { } value)
            {
                result.Add(canonical(option));
                result.Add(value);
            }
        }

        return [.. result];
    }

    /// <summary>先頭の引数が <c>completion</c> か。</summary>
    public static bool IsCompletion(string[] args) =>
        args.Length > 0 && args[0].Equals(CompletionCommand.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary><c>completion &lt;shell&gt;</c>（と、そのヘルプ・使い方の誤り）を実行する。</summary>
    /// <param name="tool">ツールの定義（補完に出すもの）。</param>
    /// <param name="args">引数。</param>
    /// <param name="stdout">スクリプトとヘルプの出力先。</param>
    /// <param name="stderr">エラーの出力先。</param>
    /// <returns>終了コード。</returns>
    public static Task<int> RunCompletionAsync(ToolSpec tool, string[] args, TextWriter stdout, TextWriter stderr)
    {
        var withCompletion = tool with { Commands = [.. tool.Commands, CompletionCommand.Spec] };

        // 実行するのは completion だけ。ほかのコマンドは今の解析が扱うので、ここには来ない
        var handlers = tool.Commands.ToDictionary(
            c => c.Name, CommandHandler (c) => (_, _) => Task.FromResult(0), StringComparer.Ordinal);
        handlers[CompletionCommand.Name] = CompletionCommand.CreateHandler(withCompletion);
        return CliApplication.RunAsync(
            withCompletion, handlers, args, stdout, stderr, TextReader.Null,
            Environment.GetEnvironmentVariable, CancellationToken.None);
    }
}

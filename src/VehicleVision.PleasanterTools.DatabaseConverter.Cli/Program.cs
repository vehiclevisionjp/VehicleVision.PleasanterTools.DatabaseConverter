using System.Globalization;
using System.Reflection;
using VehicleVision.PleasanterTools.DatabaseConverter.Core.CommandLine;
using VehicleVision.PleasanterTools.DatabaseConverter.Core.Databases;

// コンソールへ出す文字列は英語（Azure の Kudu の Debug console で日本語が化けるため）。
// stderr の非 ASCII は ? になるので、ドライバーの例外文言も英語にそろえる
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

// 実体は Core の ConverterApplication。ここは、実際の入出力・環境変数・DB 接続を結びつけるだけ。
// Ctrl+C は Core.Cli が受ける（1 回目は実行中のバッチを終えてから止め、2 回目はすぐ終了する）
var version = typeof(ConverterApplication).Assembly
    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "0.0.0";
var app = new ConverterApplication(
    new AdoDatabaseOpener(),
    Console.In,
    Console.Out,
    Console.Error,
    Environment.GetEnvironmentVariable,
    version);
return await app.RunWithConsoleAsync(args);

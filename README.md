# VehicleVision.PleasanterTools.DatabaseConverter

Pleasanter の DB を、**SQL Server・PostgreSQL・MySQL の間で相互に変換する**コマンドラインツールです。

Pleasanter 本体の CodeDefiner には `migrate`（DB 移行）があります。ただし移行元は SQL Server だけで、移行先は PostgreSQL と MySQL です。
このツールは、その先の「PostgreSQL → SQL Server」「MySQL → SQL Server」「PostgreSQL ⇄ MySQL」を含めて、対応する 3 つの DBMS の**あらゆる向き**（6 通り）を扱います。

> **開発中です（0.x）。** 実データでの運用の前に、必ず[ドライラン](#ドライラン)と、バックアップからの試し変換を行ってください。
> 仕様と未決定事項は [アーキテクチャ方針](_documents/アーキテクチャ方針.md) にあります。

## 安全上の注意

1. **まず `--dry-run`**（何を何行移すか、警告や定義の不一致を出すだけ。何も書きません）
2. **変換元と変換先の両方をバックアップ**してから実行する。変換元は止めて（Pleasanter を停止して）から変換する
3. **変換先は、Pleasanter 本体（CodeDefiner）が作った表の揃った空の DB** にする。このツールは表を作りません
   （作るのは完了の記録用の管理表 `__DatabaseConverterProgress` だけです）
4. **変換元は読み取りだけ**です（書き換えません）。SQL Server の変換元には、読み取り専用の権限の利用者を使うことを勧めます
5. 変換先の Pleasanter は、同じバージョンの CodeDefiner で作った表にしてください（列は同名のものだけを突き合わせます）
6. 接続文字列・パスワードを**引数へ直接書くことはできません**（環境変数・ファイル・標準入力）。ログにも出しません

## 導入

.NET 10 ランタイムが必要です（実行にはランタイムだけで足りますが、`dotnet tool install` には .NET 10 SDK が要ります）。次のどちらかで導入できます。

- **dotnet tool（nuget.org）**: `dotnet tool install -g VehicleVision.PleasanterTools.DatabaseConverter` で入れ、`database-converter` コマンドで実行します。更新は `dotnet tool update -g VehicleVision.PleasanterTools.DatabaseConverter` です
- **配布 ZIP（GitHub Releases）**: `VehicleVision.PleasanterTools.DatabaseConverter-<版>-portable.zip` を展開します

以下の例の `VehicleVision.PleasanterTools.DatabaseConverter` は、dotnet tool では `database-converter` に読み替えてください。

## 使い方

```text
VehicleVision.PleasanterTools.DatabaseConverter convert --from <dbms> --to <dbms> [オプション]
```

実行ファイル（`dotnet VehicleVision.PleasanterTools.DatabaseConverter.dll` でも実行できます。.NET 10 ランタイムが要ります）と、
`--from` / `--to` の値は `sqlserver` / `postgresql` / `mysql` です。**同じ DBMS 同士は引数エラー**です。

```bash
# 接続文字列は環境変数で渡す（既定の名前）
export DATABASE_CONVERTER_SOURCE_CONNECTION='Server=old-db;Database=Implem.Pleasanter;User Id=reader;Password=...;TrustServerCertificate=True'
export DATABASE_CONVERTER_TARGET_CONNECTION='Host=new-db;Database=Implem.Pleasanter;Search Path='"'"'"Implem.Pleasanter"'"'"';Username=owner;Password=...'

# 1. ドライラン
VehicleVision.PleasanterTools.DatabaseConverter convert --from sqlserver --to postgresql --dry-run
# 2. 変換
VehicleVision.PleasanterTools.DatabaseConverter convert --from sqlserver --to postgresql
# 3. 途中で止まったら、同じコマンドに --resume を付けて再実行
VehicleVision.PleasanterTools.DatabaseConverter convert --from sqlserver --to postgresql --resume
```

### オプション

| オプション | 内容 |
| --- | --- |
| `--from <dbms>` / `--to <dbms>` | 変換元と変換先の DBMS（必須） |
| `--source-connection-env <名前>` / `--target-connection-env <名前>` | 接続文字列を入れた環境変数の名前（既定は `DATABASE_CONVERTER_SOURCE_CONNECTION` / `DATABASE_CONVERTER_TARGET_CONNECTION`） |
| `--source-connection-file <パス>` / `--target-connection-file <パス>` | 接続文字列を書いたファイル（最初の空でない行）。権限を絞って置くこと |
| `--source-connection-stdin` / `--target-connection-stdin` | 標準入力から 1 行読む（どちらか一方だけ） |
| `--dry-run` | 何も書かず、何をどれだけ移すかだけ出す |
| `--resume` | 完了を記録した表をとばし、途中までの表を最初から入れ直す |
| `--tables A,B` / `--exclude-tables A,B` | 変換する表を絞る / 変換しない表を指定する |
| `--batch-size N` | バッチの行数（既定 1000、1〜100000） |
| `--max-batch-bytes N` | バッチを概算でこのバイト数でも区切る（既定 4194304）。`Binaries` などの大きな列の表で行数が減る |
| `--command-timeout 秒` | 1 つの SQL のタイムアウト（既定 600。0 は無制限） |
| `--disable-constraints` | 変換先の外部キーを、変換の間だけ無効にする（外部キーが循環する表があるとき） |
| `--cleanup-progress` | 全表が成功したら、管理表 `__DatabaseConverterProgress` を消す |
| `--json` | 結果の要約を JSON 1 行で標準出力へ出す（下の「出力と終了コード」） |
| `--help` / `-h`、`--version` | 使い方、版 |

### 出力と終了コード

- **標準出力**: 結果（表ごとの要約、ドライランの内容）と、成功時の `[OK]` の行
- **標準エラー**: 進み具合、`[WARN]` の警告、`[ERROR]` の失敗の一覧
- 出力は英語です。標準エラー・標準出力の非 ASCII の文字は `?` になります（`--json` は内容を保ちます）

| 終了コード | 意味 |
| --- | --- |
| 0 | 全件成功 |
| 1 | 失敗がある（想定外の例外を含む） |
| 2 | 引数の誤り、接続文字列の指定の誤り（環境変数が無いなど） |
| 130 | 中断（Ctrl+C） |

`--json` を付けると、標準出力には次の 1 個の JSON オブジェクトだけを出します（進み具合と警告は標準エラー）。

```json
{"command":"convert","ok":true,"exitCode":0,"errors":[],"warnings":[],
 "from":"sqlserver","to":"postgresql","dryRun":false,
 "tableCounts":{"total":1,"copied":1,"skipped":0,"failed":0,"notRun":0,"dryRun":0},
 "copiedRows":2,"failedRows":0,
 "tables":[{"name":"Items","status":"Copied","sourceRows":2,"copiedRows":2,"failedRows":0,"roundedValues":0,"verified":true}]}
```

`errors` と `warnings` の各要素は `code`・`message` と、表に関するものは `path`（`tables.<表名>`）です。
（実際の出力は 1 行です。引数や接続文字列の指定の誤り（終了コード 2）では、共通の項目だけを出します。）

### 旧版からの移行（破壊的変更）

次の版は、これまでの版と互換がありません。

| 変更 | 直し方 |
| --- | --- |
| 環境変数 `DBCONV_SOURCE_CONNECTION` → `DATABASE_CONVERTER_SOURCE_CONNECTION` | シェルの設定・ジョブ定義・CI の秘密を新名へ書き換える |
| 環境変数 `DBCONV_TARGET_CONNECTION` → `DATABASE_CONVERTER_TARGET_CONNECTION` | 同上 |
| 中断の終了コード 1 → 130 | 中断を 1 で判定している運用を見直す |
| 警告が標準出力の `WARNING:` → 標準エラーの `[WARN]` | `> out.txt` で警告まで取っていた場合は `2>&1` などで標準エラーも取る |
| エラーの接頭辞 `ERROR:` → `[ERROR]`、進み具合は標準エラー | 出力を解析するスクリプトを合わせる |

旧名の環境変数は**読みません**（エラーにもなりません）。旧名だけを設定した環境では「環境変数が無い」として終了コード 2 になります。
`--source-connection-env` などで自分の名前を指定している場合は、変更不要です。

### 接続文字列

接続文字列は各ドライバ（Microsoft.Data.SqlClient / Npgsql / MySqlConnector）の書式です。

- SQL Server: `Server=ホスト,ポート;Database=...;User Id=...;Password=...;TrustServerCertificate=True`（既定のスキーマ、通常 `dbo` の表を読み書きします）
- PostgreSQL: `Host=...;Port=...;Database=...;Username=...;Password=...;Search Path=...`。
  **Pleasanter の表はサービス名のスキーマ**（例: `Implem.Pleasanter`）にあるので、`Search Path` が要ります。
  サービス名に `.` を含むときは引用符つきで `Search Path='"Implem.Pleasanter"'` と書きます（表が見つからないときは、このことを案内して失敗します）
- MySQL: `Server=...;Port=...;Database=...;User=...;Password=...`（文字集合は `utf8mb4` で接続します）

### ドライラン

`--dry-run` は、表ごとに「コピーする行数・列」「完了済みでとばす」「途中の行を消して入れ直す」と、警告・定義の不一致を出します。何も書かず、管理表も作りません。
問題があれば終了コードは 1 です。

### 途中で止めたとき（再開の方式）

- 変換先に管理表 `__DatabaseConverterProgress` を作り、**表ごとに、コピーと整合の確認がすべて成功したときだけ**完了を記録します
- 既定では、**変換先の表が空でなければ、何も書かずに止まります**（安全側）。同じコマンドを 2 回流しても、データは重複しません
- `--resume` を付けると、完了済みの表はとばし（件数だけ確かめます）、記録の無い表に行が残っていれば**全部消して最初から**入れ直します
- 失敗（変換できない値など）のある表は完了を記録しないので、直してから `--resume` で、その表だけをやり直せます
- Ctrl+C は、実行中のバッチを終えて止まります（終了コード 130。途中の表は `--resume` で入れ直せます）。もう一度押すと、すぐ終了します

### 引数の書式とシェル補完

オプションは `--名前` のほか `-名前`・`/名前` でも指定でき、値は `名前 値`・`名前=値`・`名前:値` のいずれでも渡せます。
大文字小文字は区別しません（値は区別する場合があります）。`-?`・`/?` でもヘルプを表示します。
先頭の `help`・`version` も使えます。

シェル補完のスクリプトは `completion` で出力します。

```sh
# bash（zsh は zsh、PowerShell は powershell を指定）
source <(database-converter completion bash)
```

```powershell
database-converter completion powershell | Out-String | Invoke-Expression
```

## 何を確かめるか

- **件数と内容**: 変換のあと、変換先から読み戻した内容を、書いた値と突き合わせます（件数・主キーの集合・列ごとと行ごとのチェックサム）。確かめられなければ失敗として数えます
- **自動採番**: 変換先の続き番号を、変換元の次の番号（と変換先の最大値 + 1 の大きい方）へ合わせます（SQL Server の IDENTITY、PostgreSQL の sequence、MySQL の AUTO_INCREMENT）
- **変換できない値**（範囲外の日時、長すぎる文字列、PostgreSQL へ入れられない NUL 文字、大文字小文字・アクセントの違いで一意制約が破れる行など）は、**表・行・列を示して失敗として数え、その行だけをとばします**（黙って丸めません）。
  日時の小数秒や単精度への丸めは、丸めた数を表ごとに出します
- 型の変換表と、外部キー・採番・再開の詳細は [アーキテクチャ方針](_documents/アーキテクチャ方針.md) を読んでください

## 方針

- **変換元の DB は読み取りだけ。** 書き換えません
- **変換先の表の定義は、Pleasanter 本体（CodeDefiner）が作ったものに合わせます。** このツールは表を勝手に設計せず、変換先と変換元の実際の列を読んで、同名の列を突き合わせます
- Pleasanter 本体のコードは取り込みません（本体のソースは、挙動の事実確認の参照としてだけ読んでいます）

## ライセンス

AGPL-3.0-or-later と商用のデュアルライセンスです。詳しくは [LICENSING.md](LICENSING.md) を、貢献は [CONTRIBUTING.md](CONTRIBUTING.md) を参照してください。
依存のライセンスは [NOTICE](NOTICE) にあります（Windows の SQL Server 接続が使う `Microsoft.Data.SqlClient.SNI.runtime` だけは、独自の許諾で、再頒布の条件を NOTICE に書いています）。
開発環境と運用は [開発ガイド](_documents/開発ガイド.md) と [開発運用](_documents/開発運用.md) にあります。

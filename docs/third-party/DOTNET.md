# .NET SDK / Runtime / テストツールの調査

- 対象ブランチ: `chore/update-third-party-notices`
- 関連する全体監査: [THIRD_PARTY_AUDIT.md](../../THIRD_PARTY_AUDIT.md)

## .NET SDK / Runtime

2026-12-01 の調査記録では、Glosa の各プロジェクトは `net10.0` を対象とし、CI / Release workflow は `actions/setup-dotnet` に `10.0.x` を指定していた。リポジトリでは SDK / Runtime のパッチ番号を固定していない。

当時の調査値:
- .NET 10 最新パッチ: 10.0.15（2026-11-10）
- SDK: 10.0.404

`10.0.x` は 10.0 系の更新に追従する指定であり、既存の各配布物がどのパッチでビルドされたかは、成果物またはビルドログで確認する必要がある。

### Self-contained publish と通知ファイル

RID を指定した公開ビルドは Self-contained。公開に使用したランタイムパックから .NET Runtime の第三者通知を取得し、公開先の `licenses/dotnet-runtime-THIRD-PARTY-NOTICES.txt` にコピーする処理がある。

ただし、各 RID の公開成果物を展開して、ランタイムパックと通知ファイルの一致を照合する作業は別途必要。

## .NET 11 の確認（2026-12-04）

Windows 11 実機で次を確認した。

- プレリリース版: `0.0.5-net11.1`
- ソースコードからのビルド: 成功
- プレリリース版の起動: 成功
- ソースビルド版の起動: 成功
- Glosa の演奏: 正常
- .NET 11 への切り替えによるユーザー向けの目立った動作変化: 確認されず

**判定:** 確認した Windows 11 環境では、.NET 11 対応の起動・演奏を含む基本動作に問題なし。全 OS・全アーキテクチャの実機動作を保証する結果ではない。

## テスト専用 NuGet パッケージ

以下は `tests/Glosa.Tests/Glosa.Tests.csproj` の依存関係。通常のアプリ配布物に同梱される実行時依存関係とは分けて扱う。

| パッケージ | 調査時の Glosa バージョン | 2026-12-01 時点の NuGet 最新安定版 | 判断 |
|---|---:|---:|---|
| coverlet.collector | 6.0.4 | 10.1.0 | 更新候補。互換性検証が必要 |
| Microsoft.NET.Test.Sdk | 17.14.1 | 18.10.0 | 更新候補 |
| xunit.v3.mtp-off | 4.0.1 | 4.0.2 | 更新候補 |
| xunit.runner.visualstudio | 3.1.4 | 4.0.1 | 更新候補 |
| Avalonia.Headless | 12.1.3 | 12.2.0 | Avalonia 更新と同期候補 |

coverlet.collector は VSTest のデータコレクターとして動作する。Microsoft Testing Platform v2 とは互換性がない旨が NuGet の説明にあるため、Glosa の `xunit.v3.mtp-off` 構成でカバレッジ収集が実際に機能することを確認してから更新する。バージョン番号だけで一括更新しない。

## アプリの直接依存関係との区別

2026-12-01 の調査では、CommunityToolkit.Mvvm 8.4.2、YamlDotNet 18.1.0、Brack.NET 2.0.0、AvaloniaUI.DiagnosticsSupport 2.2.3 は、それぞれ調査時点の最新安定版と一致していた。これらはアプリ依存関係の全体監査に記録し、.NET SDK / Runtime のバージョンとは混同しない。

AvaloniaUI.DiagnosticsSupport は Debug 以外で `IncludeAssets=None`、`PrivateAssets=All` に設定されている。

## 残課題

1. CI / Release が実際に使用した SDK と Runtime のパッチ番号をログ・成果物から記録する。
2. 6 RID の公開成果物について `.deps.json`、Runtime ファイル、通知ファイルを照合する。
3. .NET 11 のテスト結果を、ライセンス通知の全 RID 実物照合完了と混同しない。
4. テストツール更新はアプリ本体の依存更新と分離し、テストとカバレッジ収集の両方を確認する。

## 参照

- [.NET 10 downloads](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy)
- [Microsoft.NET.Test.Sdk](https://www.nuget.org/packages/Microsoft.NET.Test.Sdk)
- [xunit.v3.mtp-off](https://www.nuget.org/packages/xunit.v3.mtp-off)
- [xunit.runner.visualstudio](https://www.nuget.org/packages/xunit.runner.visualstudio)
- [coverlet.collector](https://www.nuget.org/packages/coverlet.collector)

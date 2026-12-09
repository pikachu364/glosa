# Avalonia / Inter / Fluent UI の調査

- 対象ブランチ: `chore/update-third-party-notices`
- 対象: Avalonia 系 NuGet、Inter フォント、Fluent UI System Icons
- 関連する全体監査: [THIRD_PARTY_AUDIT.md](../../THIRD_PARTY_AUDIT.md)

## 現在の状態

Avalonia 関連パッケージは 12.2.1 まで更新・テストされ、主要ブランチへの反映と `SNG 0.0.4` のリリースビルドが確認されている（2026-12-04 の記録）。以下の 12.2.0 の比較は更新経緯として残す。

| パッケージ | 2026-12-01 の調査時 | その後の確認 |
|---|---:|---|
| Avalonia | 12.1.3 | 12.2.0 更新後 CI 成功、12.2.1 テスト完了 |
| Avalonia.Desktop | 12.1.3 | 同上 |
| Avalonia.Themes.Fluent | 12.1.3 | 同上 |
| Avalonia.Fonts.Inter | 12.1.3 | 同上 |
| Avalonia.Headless（テスト） | 12.1.3 | 12.2.0 更新時に同期 |
| AvaloniaUI.DiagnosticsSupport | 2.2.3 | 別バージョン系列。Release では実行時アセットを除外 |

## Avalonia 12.2.0 の検証記録（2026-12-01）

更新コミット: [df4295297218dbe7343541a37ba31dcc35f0c81b](https://github.com/pikachu364/glosa/commit/df4295297218dbe7343541a37ba31dcc35f0c81b)

- アプリの Avalonia、Avalonia.Desktop、Avalonia.Themes.Fluent、Avalonia.Fonts.Inter を 12.1.3 から 12.2.0 へ更新。
- テストの Avalonia.Headless も 12.2.0 へ更新。
- AvaloniaUI.DiagnosticsSupport は 2.2.3 のまま。
- GitHub Actions CI #80 は Windows / macOS / Ubuntu の build job を含め成功。

[CI #80](https://github.com/pikachu364/glosa/actions/runs/46567308709)

### Inter フォント

Avalonia upstream のタグ 12.1.3 と 12.2.0 で、次の6ファイルの Git blob SHA とサイズが一致した。

- Inter-Bold.ttf
- Inter-Light.ttf
- Inter-Medium.ttf
- Inter-Regular.ttf
- Inter-SemiBold.ttf
- Inter-Thin.ttf

したがって、12.2.0 更新に伴う同梱フォントファイルの変更は確認されず、NOTICE の「Inter 3.19」表記を変更する根拠はない。これはタグ間のファイル同一性確認であり、TTF の name table を独立解析したものではない。

- [Avalonia 12.1.3 の Inter assets](https://github.com/AvaloniaUI/Avalonia/tree/12.1.3/src/Avalonia.Fonts.Inter/Assets/)
- [Avalonia 12.2.0 の Inter assets](https://github.com/AvaloniaUI/Avalonia/tree/12.2.0/src/Avalonia.Fonts.Inter/Assets/)
- [Inter upstream releases](https://github.com/rsms/inter/releases)

## Fluent UI System Icons

- Glosa 側: `src/Glosa.App/Themes/Icons.axaml`
- upstream: [microsoft/fluentui-system-icons](https://github.com/microsoft/fluentui-system-icons)
- 取り込み元の版はリポジトリ内に記録されていない。
- 2026-12-01 の調査時点で upstream の公開履歴に 1.1.347（2026-11-18）、main の最新コミットは 2026-11-22。
- 必要なアイコンの差分がある場合のみ取り込む。現行データの版を推定で付与しない。

## CI と公開成果物の検証範囲

CI #80 は build / test を実行したが、RID 別 publish artifact は生成していない。そのため、CI 成功だけでは各 OS のネイティブ依存関係や通知ファイルの配置までは確定しない。

手動実行専用の `.github/workflows/audit-publish.yml` が追加されている。対象 RID は Windows（win-x64 / win-arm64）、macOS（osx-arm64 / osx-x64）、Linux（linux-x64 / linux-arm64）。artifact は OS ごとに保存し、7日後に削除する。リリース公開は行わない。ワークフロー追加時点では未実行であり、6 RID の publish 成功は未確認。

[A​udit Publish workflow](https://github.com/pikachu364/glosa/actions/workflows/audit-publish.yml)

## 2026-12-04 の確認

- Avalonia 12.2.1: テスト完了。
- 主要ブランチへの反映: 完了。
- リリースビルド: `SNG 0.0.4`。
- .NET 11 の実機テスト結果とは別に記録する。
- この確認は全 OS・全 CPU アーキテクチャの実機動作を保証しない。また、RID 別ライセンス通知の実物照合完了を意味しない。

## 残課題

1. 6 RID の公開成果物を取得し、Avalonia / SkiaSharp / HarfBuzzSharp 等の実際の解決バージョンを確認する。
2. 各成果物のネイティブファイルと `licenses/` の内容を照合する。
3. Inter の NOTICE 表記は、実際に配布されるフォントの版を確認したうえで変更する。
4. Fluent UI のアイコンは必要な差分だけを取り込み、取り込み元のコミットを記録する。

## 参照

- [Avalonia 12.2.0 NuGet](https://www.nuget.org/packages/Avalonia/12.2.0)
- [Avalonia Desktop 12.2.0](https://www.nuget.org/packages/Avalonia.Desktop/12.2.0)
- [Avalonia Fluent 12.2.0](https://www.nuget.org/packages/Avalonia.Themes.Fluent/12.2.0)
- [Avalonia Inter 12.2.0](https://www.nuget.org/packages/Avalonia.Fonts.Inter/12.2.0)
- [Avalonia Headless 12.2.0](https://www.nuget.org/packages/Avalonia.Headless/12.2.0)

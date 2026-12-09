# 第三者依存関係の全体監査

- 調査対象ブランチ: `chore/update-third-party-notices`
- 調査対象コードの基準コミット: `8ed7c1e4dafb2e1ddd22105b853d8ea991057038`
- 調査範囲: 追跡対象ファイル、全 `.csproj`、`Directory.Build.props`、公開用ビルド設定、`THIRD_PARTY_NOTICES.md`、`licenses/`
- 調査方法: プロジェクト参照・NuGet 参照・同梱ファイル・外部由来コード／データ・公開時コピー処理の静的確認

## 結論

確認したソースコード、プロジェクト参照、ビルド設定の範囲では、既存の `THIRD_PARTY_NOTICES.md` に未記載の第三者製ライブラリを新たに特定できなかった。ただし、公開成果物の実物照合は未完了であり、通知内容の完全な網羅性は確認できていない。

既存通知には、主要 NuGet パッケージ、ネイティブ描画ライブラリとその内包物、Brack、ソースに取り込まれたコード／データが記載されている。

## 直接 NuGet 依存関係（調査時点）

| パッケージ | バージョン | 用途・扱い |
|---|---:|---|
| Avalonia | 12.1.3 | UI フレームワーク |
| Avalonia.Desktop | 12.1.3 | デスクトップ実行基盤 |
| Avalonia.Themes.Fluent | 12.1.3 | Fluent テーマ |
| Avalonia.Fonts.Inter | 12.1.3 | Inter フォント |
| CommunityToolkit.Mvvm | 8.4.2 | MVVM 支援 |
| YamlDotNet | 18.1.0 | YAML 読み込み |
| Brack.NET | 2.0.0 | オーディオプラグインホスト |
| AvaloniaUI.DiagnosticsSupport | 2.2.3 | Avalonia 診断支援。Debug 以外は実行時アセットを除外 |

これは各プロジェクトの直接参照であり、推移的依存関係を含まない。Brack は隣接ソースチェックアウトまたは NuGet パッケージ参照の構成があり、いずれも Brack の通知ファイルを公開先の `licenses/Brack-THIRD_PARTY_NOTICES.md` にコピーする設定がある。

## 公開アプリに同梱される依存関係・内包物

- **.NET Runtime**: RID 指定の公開ビルドは Self-contained。ランタイムパックの通知を `licenses/dotnet-runtime-THIRD-PARTY-NOTICES.txt` にコピーする。
- **Avalonia / Inter**: UI フレームワークとフォント。詳細は [Avalonia 調査](AVALONIA.md)。
- **SkiaSharp / HarfBuzzSharp**: 描画・文字整形。ネイティブ通知は `licenses/SkiaSharp-HarfBuzzSharp-native-notices.txt`。
- **ANGLE / abseil-cpp**: 既存通知と `licenses/` 内のライセンスファイルに記載。
- **CommunityToolkit.Mvvm**: パッケージ付属の `CommunityToolkit-ThirdPartyNotices.txt` を公開対象へコピー。
- **Brack**: `Brack.Net.dll`、プラットフォーム別ネイティブライブラリ、ホスト実行ファイル等を含む構成がある。CLAP、VST 3 pluginterfaces、vst2sdk、r8brain-free-src、miniaudio、nlohmann/json、Windows MIDI Services 等は Brack 側の通知に記載。

## ソースに取り込まれた第三者由来のコード・データ

- **rcm2smf**: `src/Glosa.Core/Rcp/RcpConverter.cs`。詳細は [rcm2smf 調査](RCM2SMF.md)。
- **tone-browser**: `src/Glosa.Core/Emulation/SoundCanvasTones.txt` のモデル別 JSON 由来データ。詳細は [tone-browser 調査](TONE-BROWSER.md)。
- **Fluent UI System Icons**: `src/Glosa.App/Themes/Icons.axaml` のメニューアイコンのパスデータ。詳細は [Avalonia / UI assets 調査](AVALONIA.md)。

## NOTICE への追加が不要と判断した項目

### テスト専用 NuGet

`tests/Glosa.Tests/Glosa.Tests.csproj` に以下を確認。通常の Glosa 公開アプリに同梱される依存関係ではないため、アプリ配布物向け NOTICE とは分ける。

- coverlet.collector 6.0.4
- Microsoft.NET.Test.Sdk 17.14.1
- xunit.v3.mtp-off 4.0.1
- xunit.runner.visualstudio 3.1.4
- Avalonia.Headless 12.1.3

### AvaloniaUI.DiagnosticsSupport

2.2.3 を参照するが、Debug 以外では `IncludeAssets=None`、`PrivateAssets=All`。Release 公開物の通常の実行時依存関係とは扱いが異なる。

### CI / Release 用 GitHub Actions

`actions/checkout` と `actions/setup-dotnet` はビルド環境用であり、Glosa 実行ファイルにリンク・同梱されるアプリ依存ライブラリではない。

## 残っている確認事項

1. Windows x64/ARM64、macOS x64/ARM64、Linux x64/ARM64 の公開成果物に含まれる DLL・SO・dylib と対応する NuGet 依存関係。
2. SkiaSharp / HarfBuzzSharp とネイティブアセットの実際の解決バージョン、および対応する通知。
3. Brack をソース参照／NuGet のどちらでビルドした場合も、通知ファイルが配布物へ正しくコピーされること。
4. .NET Runtime 通知が各 RID のランタイムパックと一致すること。
5. 単一ファイル公開と通常のフォルダー公開の両方で通知ファイルが想定位置にあること。

確認には公開成果物の `.deps.json`、実ファイル一覧、`licenses/` 以下の照合が必要。現段階の結論は「静的調査の範囲で追加項目を確認できなかった」であり、「NOTICE の網羅性を確認済み」ではない。

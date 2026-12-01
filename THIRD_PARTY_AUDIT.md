# THIRD-PARTY 利用状況の追加調査

- 調査対象ブランチ: `chore/update-third-party-notices`
- 調査時点のコミット: `8ed7c1e4dafb2e1ddd22105b853d8ea991057038`
- 調査範囲: リポジトリ内の追跡対象ファイル、全 `.csproj`、`Directory.Build.props`、公開用ビルド設定、既存の `THIRD_PARTY_NOTICES.md` と `licenses/` 内の通知ファイル
- 調査方法: プロジェクト参照・NuGet 参照・同梱ファイル・外部由来と明記されたコード／データ・公開時のコピー処理を静的に確認

## 結論

今回確認したリポジトリのソースからは、既存の `THIRD_PARTY_NOTICES.md` に記載されていない、Glosa の公開アプリに追加で同梱される第三者製ライブラリは確認できませんでした。

既存の通知ファイルには、アプリ本体が利用する主要な NuGet パッケージ、ネイティブ描画ライブラリ、その内部に含まれる第三者ソフトウェア、Brack、およびソースに取り込まれたコード／データが記載されています。

ただし、これはソースコードとビルド定義を対象にした調査結果です。Windows・macOS・Linux の実際の公開成果物を展開し、ファイル単位で照合した結果ではありません。そのため、推移的依存関係の最終的な解決バージョンや、各 OS の成果物に実際に含まれるネイティブファイルまでは確定していません。

## 1. アプリ本体の NuGet 依存関係

プロジェクトファイルで確認できたアプリ本体の直接依存関係は次のとおりです。

| パッケージ | バージョン | 用途・扱い | THIRD_PARTY_NOTICES.md |
|---|---:|---|---|
| Avalonia | 12.1.3 | UI フレームワーク | 記載あり |
| Avalonia.Desktop | 12.1.3 | デスクトップ実行基盤 | Avalonia として記載あり |
| Avalonia.Themes.Fluent | 12.1.3 | Fluent テーマ | Avalonia として記載あり |
| Avalonia.Fonts.Inter | 12.1.3 | Inter フォント | Inter として記載あり |
| CommunityToolkit.Mvvm | 8.4.2 | MVVM 支援 | 記載あり。付属の第三者通知ファイルも存在 |
| YamlDotNet | 18.1.0 | YAML の読み込み | 記載あり |
| Brack.NET | 2.0.0 | オーディオプラグインホスト | 記載あり。Brack の通知を公開時にコピー |

Brack は常に NuGet パッケージとして使われるとは限りません。`Directory.Build.props` の設定により、隣接する Brack のソースチェックアウトを参照する構成と、Brack.NET パッケージを参照する構成があります。どちらの場合も、Glosa 側の公開処理は Brack の `THIRD_PARTY_NOTICES.md` を `licenses/Brack-THIRD_PARTY_NOTICES.md` として公開先へコピーするようになっています。

## 2. 公開アプリに同梱される依存関係・内包物

既存の通知ファイルに記載されている次の項目について、プロジェクト設定およびファイル配置との対応を確認しました。

- **.NET Runtime**: RID を指定した公開ビルドは Self-contained です。公開に使用したランタイムパックから .NET Runtime の第三者通知を取得し、公開先の `licenses/dotnet-runtime-THIRD-PARTY-NOTICES.txt` にコピーする処理があります。
- **Avalonia**: アプリ本体の UI フレームワークとして直接参照されています。
- **Inter**: `Avalonia.Fonts.Inter` を参照しており、フォントのライセンス本文も既存の通知ファイルに記載されています。
- **SkiaSharp / HarfBuzzSharp**: 描画・文字整形に関係する依存関係です。ネイティブ側の第三者通知ファイルが `licenses/SkiaSharp-HarfBuzzSharp-native-notices.txt` にあります。
- **ANGLE / abseil-cpp**: 既存の通知ファイルで、ANGLE とその一部に含まれる abseil-cpp が説明されています。abseil-cpp のライセンスファイルも `licenses/` にあります。
- **CommunityToolkit.Mvvm**: パッケージに付属する `CommunityToolkit-ThirdPartyNotices.txt` がリポジトリに存在し、公開対象の `licenses/*.txt` としてコピーされます。
- **Brack**: プラグインホストとネイティブライブラリ等を含みます。Brack 自身の通知ファイルを公開時に別途コピーする設定があります。

上記以外に、アプリ本体のプロジェクトファイルで直接参照されている NuGet パッケージは見つかりませんでした。

## 3. ソースに取り込まれた第三者由来のコード・データ

既存の `THIRD_PARTY_NOTICES.md` にある以下の記載について、参照先ファイルとの対応を確認しました。

- **rcm2smf**: `src/Glosa.Core/Rcp/RcpConverter.cs` が Recomposer 形式の実装を参照し、テンポ変換テーブルを取り込んでいる旨が記載されています。
- **tone-browser**: `src/Glosa.Core/Emulation/SoundCanvasTones.txt` が tone-browser のモデル別 JSON から生成されたデータである旨が記載されています。
- **Fluent UI System Icons**: `src/Glosa.App/Themes/Icons.axaml` のメニューアイコンのパスデータの由来が、ファイル内コメントにも明記されています。
- **Brack**: オーディオプラグインホストと、その内部に含まれる CLAP、VST 3 pluginterfaces、vst2sdk、r8brain-free-src、miniaudio、nlohmann/json、Windows MIDI Services などの由来が既存通知に記載されています。

リポジトリ内のアイコン SVG は Glosa 独自の図形で構成されていることを確認しました。今回のファイル一覧調査では、別の外部画像・フォント・音声ファイルが追加で同梱されている形跡は見つかりませんでした。

## 4. NOTICE への追加が不要と判断したもの

次の項目はリポジトリ内で確認できますが、公開アプリに同梱される第三者ライブラリとは区別する必要があります。

### テスト専用 NuGet パッケージ

`tests/Glosa.Tests/Glosa.Tests.csproj` には次のパッケージがあります。

- coverlet.collector 6.0.4
- Microsoft.NET.Test.Sdk 17.14.1
- xunit.v3.mtp-off 4.0.1
- xunit.runner.visualstudio 3.1.4
- Avalonia.Headless 12.1.3

これらはテストプロジェクトの依存関係です。アプリ本体の公開プロジェクトから参照されているものではなく、通常の Glosa 公開アプリに同梱される依存関係としては確認できませんでした。そのため、アプリ配布物向けの `THIRD_PARTY_NOTICES.md` に追加する対象とは現時点では判断していません。

### AvaloniaUI.DiagnosticsSupport

`src/Glosa.App/Glosa.App.csproj` は AvaloniaUI.DiagnosticsSupport 2.2.3 を参照していますが、Debug 以外では `IncludeAssets=None`、`PrivateAssets=All` に設定されています。Release 公開物へ含まれる通常の実行時依存関係とは扱いが異なるため、今回の公開アプリ向け一覧への追加は不要と判断しました。

### CI・リリース用 GitHub Actions

ワークフローでは `actions/checkout` と `actions/setup-dotnet` を利用しています。これらはビルド環境で使う GitHub Actions であり、Glosa の実行ファイルにリンクまたは同梱されるアプリ依存ライブラリではありません。アプリ配布物向けの通知一覧とは分けて扱います。

## 5. 今回の調査で新たに追加すべき項目

**ソースとプロジェクト設定から確実に追加が必要と判断できる項目は、現時点ではありません。**

既存の通知ファイルに記載されている主要な直接依存関係と、確認できたソース由来の第三者素材は、リポジトリ内の設定・ファイルと対応しています。

## 6. 残っている確認事項

次の点は、実際の公開成果物がないと確定できません。

1. 各 RID（Windows x64/ARM64、macOS x64/ARM64、Linux x64/ARM64）の公開成果物に含まれる全 DLL・SO・dylib と、対応する NuGet パッケージの完全な依存関係。
2. SkiaSharp / HarfBuzzSharp と各ネイティブアセットの実際の解決バージョン、およびそのバージョンに対応した通知内容。
3. Brack をソース参照でビルドした場合と NuGet パッケージから取得した場合の通知ファイルが、実際の配布物に正しくコピーされていること。
4. .NET Runtime の通知ファイルが、各 RID の公開に使ったランタイムパックと一致していること。
5. 単一ファイル公開と通常のフォルダー公開の両方で、通知ファイルとライセンスファイルが想定した場所に存在すること。

これらは公開成果物の `.deps.json`、ファイル一覧、および `licenses/` 以下の実ファイルを確認して完了させる項目です。

## 最終判定

今回の静的調査では、既存の `THIRD_PARTY_NOTICES.md` に未記載のアプリ同梱ライブラリは発見されませんでした。テスト専用パッケージや CI 用 Actions はアプリ配布物とは区別できるため、追加対象に含めていません。

したがって、現時点では NOTICE の項目を推測で増やす必要はありません。最終的な網羅性の確認には、各 OS の実際の公開成果物を使った依存関係・ライセンスファイルの照合が必要です。

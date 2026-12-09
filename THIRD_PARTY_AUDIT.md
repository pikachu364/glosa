# THIRD-PARTY 利用状況の追加調査

- 調査対象ブランチ: `chore/update-third-party-notices`
- 調査対象コードの基準コミット: `8ed7c1e4dafb2e1ddd22105b853d8ea991057038`
- 調査範囲: リポジトリ内の追跡対象ファイル、全 `.csproj`、`Directory.Build.props`、公開用ビルド設定、既存の `THIRD_PARTY_NOTICES.md` と `licenses/` 内の通知ファイル
- 調査方法: プロジェクト参照・NuGet 参照・同梱ファイル・外部由来と明記されたコード／データ・公開時のコピー処理を静的に確認

## 結論

今回確認したソースコード、プロジェクト参照、ビルド設定の範囲では、既存の `THIRD_PARTY_NOTICES.md` に記載されていない第三者製ライブラリを新たに特定できませんでした。ただし、公開成果物の実物照合は未完了です。このため、公開アプリに含まれる第三者製ライブラリと通知内容がすべて網羅されている、とまでは結論づけていません。

既存の通知ファイルには、アプリ本体が利用する主要な NuGet パッケージ、ネイティブ描画ライブラリ、その内部に含まれる第三者ソフトウェア、Brack、およびソースに取り込まれたコード／データが記載されています。

ただし、これはソースコードとビルド定義を対象にした調査結果です。Windows・macOS・Linux の実際の公開成果物を展開し、ファイル単位で照合した結果ではありません。そのため、推移的依存関係の最終的な解決バージョンや、各 OS の成果物に実際に含まれるネイティブファイルまでは確定していません。

## 1. アプリケーションを構成する各プロジェクトの直接 NuGet 依存関係

以下は、アプリケーションを構成する各プロジェクトの `.csproj` で確認できた直接の NuGet 参照です。すべてが `Glosa.App.csproj` に記載されているという意味ではありません。推移的依存関係はこの表に含めていません。

| パッケージ | バージョン | 用途・扱い | THIRD_PARTY_NOTICES.md |
|---|---:|---|---|
| Avalonia | 12.1.3 | UI フレームワーク | 記載あり |
| Avalonia.Desktop | 12.1.3 | デスクトップ実行基盤 | Avalonia として記載あり |
| Avalonia.Themes.Fluent | 12.1.3 | Fluent テーマ | Avalonia として記載あり |
| Avalonia.Fonts.Inter | 12.1.3 | Inter フォント | Inter として記載あり |
| CommunityToolkit.Mvvm | 8.4.2 | MVVM 支援 | 記載あり。付属の第三者通知ファイルも存在 |
| YamlDotNet | 18.1.0 | YAML の読み込み | 記載あり |
| Brack.NET | 2.0.0 | オーディオプラグインホスト | 記載あり。Brack の通知を公開時にコピー |
| AvaloniaUI.DiagnosticsSupport | 2.2.3 | Avalonia の診断支援（Release では実行時アセットを除外） | Debug 以外は `IncludeAssets=None`、`PrivateAssets=All` |

この表はアプリケーションを構成する各プロジェクトの直接参照をまとめたものです。Avalonia の推移的依存関係など、`.csproj` から直接参照されていないパッケージは含めていません。

Brack は常に NuGet パッケージとして使われるとは限りません。`Directory.Build.props` の設定により、隣接する Brack のソースチェックアウトを参照する構成と、Brack.NET パッケージを参照する構成があります。どちらの場合も、Glosa 側の公開処理は Brack の `THIRD_PARTY_NOTICES.md` を `licenses/Brack-THIRD_PARTY_NOTICES.md` として公開先へコピーするようになっています。

## 2. 公開アプリに同梱される依存関係・内包物

既存の通知ファイルに記載されている次の項目について、プロジェクト設定およびファイル配置との対応を確認しました。

- **.NET Runtime**: RID を指定した公開ビルドは Self-contained です。公開に使用したランタイムパックから .NET Runtime の第三者通知を取得し、公開先の `licenses/dotnet-runtime-THIRD-PARTY-NOTICES.txt` にコピーする処理があります。
- **Avalonia**: アプリ本体の UI フレームワークとして直接参照されています。
- **Inter**: `Avalonia.Fonts.Inter` を参照しており、フォントのライセンス本文も既存の通知ファイルに記載されています。
- **SkiaSharp / HarfBuzzSharp**: 描画・文字整形に関係する依存関係です。ネイティブ側の第三者通知ファイルが `licenses/SkiaSharp-HarfBuzzSharp-native-notices.txt` にあります。
- **ANGLE / abseil-cpp**: 既存の通知ファイルで、ANGLE とその一部に含まれる abseil-cpp が説明されています。abseil-cpp のライセンスファイルも `licenses/` にあります。
- **CommunityToolkit.Mvvm**: パッケージに付属する `CommunityToolkit-ThirdPartyNotices.txt` がリポジトリに存在し、公開対象の `licenses/*.txt` としてコピーされます。
- **Brack**: Brack は Glosa のソースに取り込まれたコードではなく、別プロジェクト／パッケージとしてビルド・参照される依存コンポーネントです。`Brack.Net.dll`、プラットフォーム別ネイティブライブラリ、ホスト実行ファイル等が公開アプリに含まれる構成があります。Brack 内部に含まれる CLAP、VST 3 pluginterfaces、vst2sdk、r8brain-free-src、miniaudio、nlohmann/json、Windows MIDI Services などの由来は Brack 側の通知に記載されており、その通知ファイルを公開時に別途コピーする設定があります。

## 3. ソースに取り込まれた第三者由来のコード・データ

既存の `THIRD_PARTY_NOTICES.md` にある以下の記載について、参照先ファイルとの対応を確認しました。

- **rcm2smf**: `src/Glosa.Core/Rcp/RcpConverter.cs` が Recomposer 形式の変換処理を実装しています。上流との差分は「9.1」に整理しています。
- **tone-browser**: `src/Glosa.Core/Emulation/SoundCanvasTones.txt` は tone-browser のモデル別 JSON を元にしたデータです。Glosa が利用するモデルの音色・ドラムマップを上流の取り込み基準コミットと比較した結果、再生成が必要なマップ差分は確認されませんでした。
- **Fluent UI System Icons**: `src/Glosa.App/Themes/Icons.axaml` のメニューアイコンのパスデータの由来が、ファイル内コメントにも明記されています。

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

## 5. 今回の調査で新たに追加が必要と判断できた項目

今回確認したソースコードとプロジェクト設定の範囲では、既存の通知ファイルに記載されていない項目を新たに特定できませんでした。ただし、これは「追加項目が存在しない」と確定したことを意味しません。公開成果物の実物照合が未完了であり、推移的依存関係やプラットフォーム別ネイティブアセットを含む最終的な網羅性は未確定です。

## 6. 残っている確認事項

次の点は、実際の公開成果物がないと確定できません。

1. 各 RID（Windows x64/ARM64、macOS x64/ARM64、Linux x64/ARM64）の公開成果物に含まれる全 DLL・SO・dylib と、対応する NuGet パッケージの完全な依存関係。
2. SkiaSharp / HarfBuzzSharp と各ネイティブアセットの実際の解決バージョン、およびそのバージョンに対応した通知内容。
3. Brack をソース参照でビルドした場合と NuGet パッケージから取得した場合の通知ファイルが、実際の配布物に正しくコピーされていること。
4. .NET Runtime の通知ファイルが、各 RID の公開に使ったランタイムパックと一致していること。
5. 単一ファイル公開と通常のフォルダー公開の両方で、通知ファイルとライセンスファイルが想定した場所に存在すること。

これらは公開成果物の `.deps.json`、ファイル一覧、および `licenses/` 以下の実ファイルを確認して完了させる項目です。

## 最終判定

今回の静的調査では、既存の `THIRD_PARTY_NOTICES.md` に未記載の項目を新たに特定できませんでした。また、テスト専用パッケージや CI 用 Actions は、通常のアプリ配布物に同梱される実行時依存関係とは区別しています。

ただし、公開成果物の実物を展開して依存関係・ネイティブファイル・通知ファイルを照合する作業は未完了です。したがって、現段階の結論は「静的調査の範囲では追加項目を確認できなかった」であり、「NOTICE の網羅性が確認済み」ではありません。

## 7. バージョン比較（2026-12-01 時点）

以下は、リポジトリに固定されているバージョンと、調査時点で upstream / NuGet に公開されている最新安定版の比較です。プレビュー版は原則として候補に含めていません。「最新」は更新推奨を意味せず、互換性・実際の同梱有無を別途確認する必要があります。

### 7.1 アプリケーションを構成する各プロジェクトの直接依存関係

| パッケージ | Glosa の現状 | upstream の最新安定版 | 差分・扱い |
|---|---:|---:|---|
| Avalonia | 12.1.3 | 12.2.0 | 更新候補。Avalonia 系をまとめて更新する |
| Avalonia.Desktop | 12.1.3 | 12.2.0 | 更新候補。Avalonia 本体と同じ版に揃える |
| Avalonia.Themes.Fluent | 12.1.3 | 12.2.0 | 更新候補。Avalonia 本体と同じ版に揃える |
| Avalonia.Fonts.Inter | 12.1.3 | 12.2.0 | 更新候補。ただし内包フォントの版も確認する |
| CommunityToolkit.Mvvm | 8.4.2 | 8.4.2 | 最新と一致。更新不要 |
| YamlDotNet | 18.1.0 | 18.1.0 | 最新と一致。更新不要 |
| Brack.NET | 2.0.0 | 2.0.0 | 最新公開リリースと一致。更新不要 |
| AvaloniaUI.DiagnosticsSupport | 2.2.3 | 2.2.3 | 最新と一致。Release では IncludeAssets=None の設定 |

Avalonia 12.2.0 は 2026-11-23 公開。Glosa は現在 12.1.3 を参照しているため、4 パッケージを 12.2.0 に揃えるのが最も明確な更新候補です。DiagnosticsSupport は Avalonia 本体とは別のバージョン系列で、現行 2.2.3 が最新です。

### 7.2 テスト専用依存関係

これらは tests/Glosa.Tests の依存関係であり、通常の Glosa 配布物に同梱するアプリ実行時依存関係とは分けて扱います。

| パッケージ | Glosa の現状 | NuGet の最新安定版 | 差分・扱い |
|---|---:|---:|---|
| coverlet.collector | 6.0.4 | 10.1.0 | 更新候補。テスト実行方式との互換性確認が必要 |
| Microsoft.NET.Test.Sdk | 17.14.1 | 18.10.0 | 更新候補 |
| xunit.v3.mtp-off | 4.0.1 | 4.0.2 | 更新候補 |
| xunit.runner.visualstudio | 3.1.4 | 4.0.1 | 更新候補 |
| Avalonia.Headless | 12.1.3 | 12.2.0 | Avalonia 系更新時に同じ 12.2.0 へ揃える候補 |

coverlet.collector は VSTest のデータコレクターとして動作するパッケージです。Microsoft Testing Platform v2 とは互換性がない旨が NuGet の説明にあるため、Glosa の xunit.v3.mtp-off 構成で実際にカバレッジ収集が機能することを確認してから更新します。バージョン番号だけを見て一括更新しないでください。

### 7.3 .NET SDK / Runtime

Glosa の各プロジェクトは net10.0 を対象とし、CI / Release workflow は actions/setup-dotnet に 10.0.x を指定しています。したがって、リポジトリには SDK / Runtime のパッチ番号を固定する設定がありません。

調査時点の .NET 10 最新パッチは 10.0.15（2026-11-10）、SDK は 10.0.404 です。10.0.x 指定は 10.0 系の更新を追従する設定ですが、個々の既存配布物がどのパッチでビルドされたかは、各配布物・ビルドログで確認する必要があります。

### 7.4 ソースに取り込まれたコード・データ・フォント

| 対象 | Glosa 内の現状 | upstream の最新確認値 | 更新判断 |
|---|---|---|---|
| Inter font | NOTICE に Inter 3.19 と記載。Avalonia.Fonts.Inter 12.1.3 経由 | Inter 4.1（upstream release） | Avalonia.Fonts.Inter 12.2.0 が実際にどのフォント版を含むかを確認してから NOTICE を更新 |
| Fluent UI System Icons | Icons.axaml にパスデータを取り込み。取り込み元の版は記録されていない | upstream の公開履歴に 1.1.347（2026-11-18）。main の最新コミットは 2026-11-22 | 必要なアイコンの差分がある場合のみ取り込み。現行データの版を推定で付けない |
| rcm2smf | RcpConverter.cs の形式処理・テンポテーブルに由来 | リリースタグなし。確認した upstream HEAD は e797097（2026-10-31） | 変換処理に複数の差分あり。修正候補とGlosa固有仕様を「9.1」に整理 |
| tone-browser | SoundCanvasTones.txt がモデル別 JSON から生成されたデータ | 確認した upstream HEAD は 164fa0c（2026-10-04） | Glosa が利用するモデルの toneMaps / drumMaps に差分なし。現時点で再生成不要（「9.2」参照） |

Fluent UI System Icons、rcm2smf、tone-browser は、Glosa が NuGet パッケージとして参照しているわけではありません。従って upstream の版が進んでも Glosa 側へ自動反映されるものではなく、取り込み済みファイルとの比較が必要です。

### 7.5 推移的・ネイティブ依存関係で未確定のもの

SkiaSharp / HarfBuzzSharp とそのネイティブライブラリ、ANGLE / abseil-cpp、Brack 内部の miniaudio 等は NOTICE に記載されていますが、リポジトリ内に解決済み依存バージョンを固定する lock file や公開成果物の .deps.json は確認できていません。

このため、各 upstream の最新バージョンを Glosa の現行バージョンと直接比較するのはまだ不適切です。特に Avalonia の更新で推移的依存の組み合わせも変わる可能性があるため、先に各 RID の Release publish を行い、.deps.json と実ファイルから実際の解決バージョンを採取します。その後に個々のネイティブ依存の更新要否を判断します。

### 7.6 着手順の提案

1. **Avalonia 系を 12.2.0 に揃える** — 現在の直接依存で明確な更新差分があり、UI とプラットフォーム依存に影響するため最初に行う。Avalonia.Headless も同じ変更単位で揃え、Windows / macOS / Linux のビルドとテストを行う。
2. **テストツール群を別変更で更新する** — Microsoft.NET.Test.Sdk、xUnit、runner を更新し、coverlet は互換性とカバレッジ収集を確認してから決める。アプリ本体の更新と混ぜない。
3. **各 RID の公開成果物を採取して依存バージョンを確定する** — .deps.json、DLL / SO / dylib、runtimes 以下のファイル、licenses 以下の通知を照合する。SkiaSharp / HarfBuzzSharp / Brack 内部ライブラリはこの段階で判断する。
4. **Inter・Fluent UI・rcm2smf・tone-browser の取り込み差分を確認する** — これらはパッケージ更新ではないため、必要なデータ・コードだけを個別に反映する。rcm2smf は「9.1」の優先順位で修正を検討し、tone-browser は現時点でデータ再生成を行わない。
5. **CommunityToolkit.Mvvm、YamlDotNet、Brack.NET、DiagnosticsSupport は保留** — 調査時点で固定バージョンが最新安定版と一致している。

### 参照した upstream / package 情報

- Avalonia 12.2.0: https://www.nuget.org/packages/Avalonia/12.2.0
- Avalonia.Desktop 12.2.0: https://www.nuget.org/packages/Avalonia.Desktop/12.2.0
- Avalonia.Themes.Fluent 12.2.0: https://www.nuget.org/packages/Avalonia.Themes.Fluent/12.2.0
- Avalonia.Fonts.Inter 12.2.0: https://www.nuget.org/packages/Avalonia.Fonts.Inter/12.2.0
- Avalonia.Headless 12.2.0: https://www.nuget.org/packages/Avalonia.Headless/12.2.0
- CommunityToolkit.Mvvm: https://www.nuget.org/packages/CommunityToolkit.Mvvm
- YamlDotNet: https://www.nuget.org/packages/YamlDotNet
- Brack releases: https://github.com/hsshss/brack/releases
- .NET 10 downloads: https://dotnet.microsoft.com/en-us/download/dotnet/10.0
- .NET support policy: https://dotnet.microsoft.com/en-us/platform/support/policy
- Microsoft.NET.Test.Sdk: https://www.nuget.org/packages/Microsoft.NET.Test.Sdk
- xunit.v3.mtp-off: https://www.nuget.org/packages/xunit.v3.mtp-off
- xunit.runner.visualstudio: https://www.nuget.org/packages/xunit.runner.visualstudio
- coverlet.collector: https://www.nuget.org/packages/coverlet.collector
- AvaloniaUI.DiagnosticsSupport: https://www.nuget.org/packages/AvaloniaUI.DiagnosticsSupport
- Inter: https://github.com/rsms/inter/releases
- Fluent UI System Icons: https://github.com/microsoft/fluentui-system-icons
- rcm2smf: https://github.com/shingo45endo/rcm2smf
- tone-browser: https://github.com/shingo45endo/tone-browser


## 8. Avalonia 12.2.0 更新後の GitHub 上での確認（2026-12-01）

### 8.1 更新と CI

Avalonia 関連パッケージを次のように更新した。

- アプリ: `Avalonia`、`Avalonia.Desktop`、`Avalonia.Themes.Fluent`、`Avalonia.Fonts.Inter` を 12.1.3 から 12.2.0 へ更新。
- テスト: `Avalonia.Headless` を 12.1.3 から 12.2.0 へ更新。
- `AvaloniaUI.DiagnosticsSupport` は別バージョン系列のため 2.2.3 のまま。

更新コミット: [df4295297218dbe7343541a37ba31dcc35f0c81b](https://github.com/pikachu364/glosa/commit/df4295297218dbe7343541a37ba31dcc35f0c81b)

GitHub Actions の CI #80 は Windows / macOS / Ubuntu の各 build job を含めて成功した。

[CI #80](https://github.com/pikachu364/glosa/actions/runs/46567308709)

### 8.2 Inter フォントの差分

Avalonia upstream のタグ `12.1.3` と `12.2.0` の Git tree を比較した。両タグの `src/Avalonia.Fonts.Inter/Assets/` にある次の6ファイルは、すべて Git blob SHA とファイルサイズが一致していた。

- Inter-Bold.ttf
- Inter-Light.ttf
- Inter-Medium.ttf
- Inter-Regular.ttf
- Inter-SemiBold.ttf
- Inter-Thin.ttf

したがって、Avalonia 12.2.0 への更新によって、このパッケージに含まれる Inter フォントファイル自体は変わっていない。今回の Avalonia 更新に伴って `THIRD_PARTY_NOTICES.md` の Inter バージョン表記を変更する根拠はなく、既存の「Inter 3.19」表記を維持する。

ただし、今回の GitHub 上の確認は upstream タグ間のファイル同一性確認であり、TTF 内部の name table 等を解析してフォントの版番号そのものを独立検証したものではない。

[Avalonia 12.1.3 の Inter assets](https://github.com/AvaloniaUI/Avalonia/tree/12.1.3/src/Avalonia.Fonts.Inter/Assets/)  
[Avalonia 12.2.0 の Inter assets](https://github.com/AvaloniaUI/Avalonia/tree/12.2.0/src/Avalonia.Fonts.Inter/Assets/)

### 8.3 GitHub Actions 成果物の制約

CI #80 の workflow run には Actions artifact が存在しなかった。現在の `.github/workflows/ci.yml` は Release 構成での `dotnet build` とテストを実行するが、RID ごとの `dotnet publish` や成果物のアップロードは行わない。

実際の配布物を作成する `.github/workflows/release.yml` は、GitHub Release の公開または手動実行時にタグを指定して起動し、生成した ZIP / tar.gz を GitHub Release にアップロードする構成である。

このため、CI #80 の成功だけでは、各 RID の公開成果物に含まれる推移的 NuGet 依存関係、ネイティブ DLL / SO / dylib、Brack の実ファイル、通知ファイルの配置までは確認できない。これらは公開成果物を生成・取得して展開した段階で確認する。

### 8.4 現時点の判定

- Avalonia 12.2.0 への更新は CI #80 で Windows / macOS / Ubuntu のビルド・テストを通過した。ただし、これはビルド・テストの成功であり、GUI アプリの起動確認や公開成果物の検証ではない。
- Inter の同梱フォントファイルは Avalonia 12.1.3 と 12.2.0 で同一。今回の更新に伴う NOTICE の変更は不要と判断した。
- 公開成果物が CI #80 から得られないため、RID ごとの最終依存関係とライセンスファイルの実物照合は未完了。

### 8.5 監査用公開ワークフローの追加

CI から RID 別の公開成果物を取得できるように、手動実行専用の `.github/workflows/audit-publish.yml` を追加した。

- Windows: `win-x64`、`win-arm64`
- macOS: `osx-arm64`、`osx-x64`
- Linux: `linux-x64`、`linux-arm64`
- 各 OS の既存パッケージスクリプトを利用し、Release と同じ形式の ZIP / tar.gz を生成する。
- GitHub Actions artifact として OS ごとに保存し、7日後に自動削除する。
- アプリのリリース公開や GitHub Release へのアップロードは行わない。
- 手動実行時に選択したブランチのコミットをチェックアウトしてビルドする。

ワークフローは [Audit Publish](https://github.com/pikachu364/glosa/actions/workflows/audit-publish.yml) から、対象ブランチ `chore/update-third-party-notices` を選択して Run workflow を実行する。完了後、run の Artifacts に Windows / macOS / Linux の3つの ZIP artifact が表示される。

今回の変更はワークフロー定義の追加までであり、まだ実行していない。したがって、6 RID の公開ビルド成功や artifact の生成は未確認である。

## 9. rcm2smf / tone-browser の upstream 差分調査（2026-12-02）

この節は、Glosa の chore/update-third-party-notices ブランチにある取り込み済みコード・データと、各 upstream の確認したコミットを比較した結果です。NuGet のようなパッケージ更新ではなく、Glosa に取り込まれた実装・生成データの同期要否を評価しています。

### 9.1 rcm2smf

- Glosa 側: src/Glosa.Core/Rcp/RcpConverter.cs、tests/Glosa.Tests/RcpConverterTests.cs、tests/Glosa.Tests/RcpBuilder.cs
- upstream: https://github.com/shingo45endo/rcm2smf
- 比較した upstream HEAD: e7970973908ae2e49a64754a61fb1c395279f586（2026-10-31）

#### 修正優先度が高い差分

| 項目 | Glosa の現状 | upstream の実装・修正 | 評価 |
|---|---|---|---|
| Yamaha イベント 0xD1 / 0xD2 | D1=Yamaha Device、D2=Yamaha Parameter | D1=Yamaha Parameter、D2=Yamaha Device | イベントの解釈が逆。Yamaha SysEx の生成結果に影響するため修正候補。Glosa の既存テストも旧割り当てを期待しているため更新が必要。[upstream commit 6053785](https://github.com/shingo45endo/rcm2smf/commit/6053785946) |
| 未知イベントのステップ時間 | switch の既定処理で st=0 とする | 0xF0 未満の未知イベントではステップ時間を維持 | 後続イベントのタイミングが前に詰まる可能性がある。既存テストは未知イベントが時間を消費しない前提なので、仕様とテストの見直しが必要。[upstream commit c845e96](https://github.com/shingo45endo/rcm2smf/commit/c845e963b0) |
| BankPrg / BankPrgL | BankPrg は CC#0 のみ、BankPrgL は CC#32 のみを送信 | MSB / LSB の両方を送信し、未指定側を 0 にする | Bank Select の出力が不完全。既存の MIDI 出力テストも期待値を更新する必要がある。[upstream commit 6c48eab](https://github.com/shingo45endo/rcm2smf/commit/6c48eab557) |
| Key Pressure と移調 | Key Pressure のノート番号にトラックの keyShift を適用しない | 通常ノートと同様に移調し、範囲外を処理 | 移調された曲で Key Pressure の対象ノートがずれる可能性がある。移調を含むテストを追加する候補。[upstream commit 9b4dab3](https://github.com/shingo45endo/rcm2smf/commit/9b4dab39b7bd) |
| 明示的な TrackEnd がない場合のノート終了 | TrackEnd イベントがなければ、残存ノートの終了処理を行わない | トラック終端で残存ノートを閉じる | ノートがSMF上で終了しない可能性がある。RCP2 のトラック境界・終端探索にも別の懸念があるため、パーサーと変換処理を合わせて検証する。[upstream commit 02bfe42](https://github.com/shingo45endo/rcm2smf/commit/02bfe424c7) |

上記は upstream の変更をそのまま機械的に移植するという意味ではありません。特に Yamaha イベントID、未知イベントのステップ時間、Bank Select は、Glosa 側の既存テストが現行動作を固定しているため、RCP仕様と期待される SMF 出力を確認したうえで修正する必要があります。

#### 仕様判断が必要な差分

| 項目 | Glosa の現状 | upstream との差 | 判断 |
|---|---|---|---|
| SysEx の [ch] 置換 | 複数ポート使用時はグローバルチャンネル番号（0～31）を使用 | upstream はポート内チャンネル番号（0～15）を使用 | Glosa の既存テストはグローバル番号を期待している。MIDIポートをまたぐ場合の Glosa の仕様を決めてから変更する。[upstream commit 3b54c73](https://github.com/shingo45endo/rcm2smf/commit/3b54c73ed8) |
| ポート使用状況の判定 | トラックヘッダーの MIDI チャンネルを基準に _spread を判定 | upstream はトラック内の MIDI_CH イベントによる変更も考慮 | Glosa はポート情報を別途保持しているため、upstream の判定方法をそのまま移植せず、SysEx 置換との関係を確認する |
| チャンネルOFFのトラックからの SysEx | [ch] を含まないユーザー定義 SysEx は送信するテストがある | upstream ではチャンネルOFFの場合の SysEx 送信を抑制する修正がある | 既存テストが明示する Glosa の挙動を維持するか、上流仕様に合わせるか決定が必要。[upstream commit 0a72f0e](https://github.com/shingo45endo/rcm2smf/commit/0a72f0e55731) |
| 7bit 範囲外のデータ | 範囲外の値を持つイベントを出力しない | upstream は設定により値を7bitにマスクする処理を持つ | 不正値を破棄する Glosa の方針を維持するか、互換性のためマスクするか決定が必要。[upstream commit 3b31ccb](https://github.com/shingo45endo/rcm2smf/commit/3b31ccbb4236) |

#### その他の機能差

- **拍子情報**: upstream は RCP ヘッダーの拍子情報を読み取り、SMF の Time Signature に反映する。Glosa 側の Song / RcpBuilder は現状この情報を十分に保持・検証していない。初期拍子の対応を追加する場合は、パーサー、内部モデル、SMF出力、テストをまとめて変更する必要がある。[upstream commit bffe394](https://github.com/shingo45endo/rcm2smf/commit/bffe39441584)
- **MusicKey**: Glosa は MusicKey イベントをメタイベントにせず、ステップ時間をリセットする処理にとどまる。upstream は Key Signature メタイベントを出力する。曲中の調号情報を保持する機能差である。
- **ExternalCommand / KeyScan**: upstream は Cue Point 等のメタイベントとして情報を残すが、Glosa は現在これらを変換結果に保持しない。通常のノート再生への影響は限定的だが、元データの情報保持には差がある。
- **UserPrg（0xE0）**: upstream にイベント定義がある一方、Glosa は対応していない。単純な Program Change と同一視できるかは、ユーザープログラムの意味を確認してから判断する。
- **追加ヘッダー情報**: upstream はバスモード、リズム割当、SMPTE offset、locate位置、トラック種別・生のブロック情報等も読み取る。現状これらが Glosa の MIDI 変換に必要とは確認できず、直ちに取り込む優先度は低い。

#### Glosa 側ですでに同等の処理がある項目

- **テンポ変換テーブル**: Glosa の GlideSteps は upstream の gradSteps と一致している。テーブルの再取り込みは不要。
- **負の時刻の補正**: Glosa の SmfTrack.Added は負の tick を 0 に補正する。負の ST+ による時刻補正は、現行コードで一定の対応があるため、未対応項目として扱わない。
- **ノート開始後のチャンネル変更**: Glosa はノート開始時のチャンネル・ポート情報を保持して Note Off を出す仕組みがあり、既存テストでも検証されている。

#### rcm2smf の対応方針

1. Yamaha D1/D2、未知イベントの時間、Bank Select、Key Pressure の差を優先して、RCP仕様と出力期待値を確認する。
2. TrackEnd のないトラックのノート終了処理を検討する。同時に RCP2 のトラックサイズと終端探索を見直し、後続トラックを誤って読み込まないことを確認する。
3. 初期拍子と MusicKey の SMF メタイベント対応を、内部モデルの変更を含めて検討する。
4. [ch]、ポート判定、チャンネルOFF時の SysEx、範囲外データは Glosa の既存仕様を明文化してから判断する。
5. UserPrg、Cue Point、追加ヘッダー情報は、必要な機能要件が明確になった段階で検討する。

この調査はソースコード・テスト・upstream のコミット差分に基づく静的比較です。実際の RCP / G36 ファイルを用いた変換結果の比較や、修正後のテスト実行はまだ行っていません。

### 9.2 tone-browser

- Glosa 側: src/Glosa.Core/Emulation/SoundCanvasTones.txt
- upstream: https://github.com/shingo45endo/tone-browser
- Glosa のデータが参照する upstream コミット: f424a483b3eb6cb746087a6e575cc75b57d2c6b3
- 比較した upstream HEAD: 164fa0c15bbc2f6e04c88e2a881bcb4987dfeafc

Glosa の SoundCanvasTones.txt に含まれるモデルに対応する JSON のうち、SC-33、SC-55mkII、SC-88、SC-88Pro、SC-8850 を比較した。Glosa が使用する音色・ドラムマップに関係する toneMaps と drumMaps は、比較した対象モデルで差分がなかった。

SC-33 と SC-55mkII の JSON ファイル自体には変更があるが、確認した変更はマップ以外のデータであり、Glosa が生成済みテーブルとして取り込んでいる音色・ドラムマップには影響しない。SC-88、SC-88Pro、SC-8850 についても、今回比較したマップに差分は確認されなかった。

upstream には Glosa が現在使用していない新しいモデルデータも追加されているが、現行 SoundCanvasTones.txt の生成対象ではない。

**判断：今回確認した upstream の差分を理由とする SoundCanvasTones.txt の再生成は不要。** 参照コミットのコメントを最新確認値に更新することは可能だが、実データを変更する必要は確認されなかった。

比較範囲は Glosa が使用するモデルの音色・ドラムマップであり、tone-browser 全モデルの全フィールドや、将来追加されるモデルまで網羅した監査ではない。

参照:
- [tone-browser の比較](https://github.com/shingo45endo/tone-browser/compare/f424a483b3eb6cb746087a6e575cc75b57d2c6b3...164fa0c15bbc2f6e04c88e2a881bcb4987dfeafc)
- [Glosa の SoundCanvasTones.txt](https://github.com/pikachu364/glosa/blob/chore/update-third-party-notices/src/Glosa.Core/Emulation/SoundCanvasTones.txt)

## 10. .NET 11 / Avalonia 12.2.1 のテスト結果（2026-12-04）

### 10.1 .NET 11 対応の実機テスト

.NET 11 対応について、CI のチェックに加えて Windows 11 実機での確認を完了した。

- プレリリース版: `0.0.5-net11.1`
- ソースコードからのビルド: 成功
- プレリリース版の起動: 成功
- ソースビルド版の起動: 成功
- Glosa の演奏: 正常
- .NET 11 への切り替えによるユーザー向けの目立った動作変化: 確認されず

.NET 11 への変更は実行基盤の更新であり、画面や演奏機能に目立った変化がないこと自体は異常ではない。今回のテストでは、少なくとも確認した Windows 11 環境において、起動と演奏を含む基本動作に問題がないことを確認した。

**判定: .NET 11 対応は、CI および Windows 11 実機での確認範囲において成功。**

### 10.2 Avalonia 12.2.1 のテスト

Avalonia 関連パッケージを 12.2.1 に更新した状態でテストを完了した。

- Avalonia 12.2.1: テスト完了
- 主要ブランチへの反映: 完了
- リリースビルド: `SNG 0.0.4`

Avalonia 12.2.1 はテスト済みのバージョンとして記録する。Avalonia の更新は主要ブランチへ反映済みであり、.NET 11 対応の作業ブランチとは別に扱う。

**判定: Avalonia 12.2.1 はテスト完了。主要ブランチへの反映および `SNG 0.0.4` のリリースビルドを確認。**

### 10.3 今回の確認範囲と留意点

この節は、ユーザーによる Windows 11 実機テストの結果を記録したものです。全 OS・全 CPU アーキテクチャでの実機動作を保証するものではありません。また、.NET 11 対応の完了は、第三者依存関係・ライセンス通知の全 RID 実物照合が完了したことを意味しません。

.NET 11 と Avalonia 12.2.1 の検証結果は、第三者ライブラリのバージョン・ライセンス情報の調査結果とは分けて記録します。

## 11. RCP 系コンバーターの追加調査（2026-12-09）

### 11.1 調査対象と基準

- 対象ブランチ: `chore/update-third-party-notices`
- Glosa の実装: `src/Glosa.Core/Rcp/RcpConverter.cs`
- Glosa のテスト: `tests/Glosa.Tests/RcpConverterTests.cs`
- テスト用データ生成: `tests/Glosa.Tests/RcpBuilder.cs`
- upstream: [shingo45endo/rcm2smf](https://github.com/shingo45endo/rcm2smf)
- upstream の確認 HEAD: [e7970973908ae2e49a64754a61fb1c395279f586](https://github.com/shingo45endo/rcm2smf/commit/e7970973908ae2e49a64754a61fb1c395279f586)（2026-10-31）
- Glosa の確認したソース blob: `RcpConverter.cs` = `fb7045f5cad428ee74c57c28e20c490ca01b98ea`

この調査では RCP / R36 / G36 / G18 を一つの RCP 系変換機能として扱う。MCP は upstream の対応対象だが、Glosa の現在の `RcpConverter.IsRecomposer` は RCP 2.x と RCP 3.0 のシグネチャのみを受け付けるため、今回の更新対象には含めない。

### 11.2 Glosa の実装構造と形式カバレッジ

Glosa は独立した4つのコンバーターではなく、`RcpConverter` が2種類のイベント配置を読み取り、共通の変換処理へ渡す構造である。

| Glosa 側の入口 | バイナリ配置 | イベント長 | 共通変換 |
|---|---|---:|---|
| RCP / R36 | RCP 2.x | 4 bytes | `Writer` |
| G36 / G18 | RCP 3.0 | 6 bytes | `Writer` |

RCP 2.x は `ReadRcp2`、RCP 3.0 は `ReadRcp3` で読み取り、イベントを `Event(Cmd, St, Gt, Vel, At)` に正規化している。ループ・繰り返し小節を `Unroll` で展開した後、共通の `Writer.Convert` が SMF を生成する。

テスト用 `RcpBuilder` は RCP 2.x と G36（RCP 3.0）の2種類を生成できる。一方、R36 と G18 を個別に識別・検証する専用フィクスチャは現状確認できない。したがって、現行テストが2つのバイナリ配置を検証していることと、R36 / G18 の実ファイル互換性が検証済みであることは区別する。更新時には実ファイルまたは仕様に基づく専用フィクスチャを追加する。

### 11.3 upstream の最新コミットで増えた解析情報

upstream HEAD `e797097` は「Read all the known fields of RCP, G36, and MCP files」。RCP 2.x と G36 のヘッダー・トラックから、従来読み捨てていた既知フィールドを保持する変更である。

| 形式 | upstream が追加で保持する情報 | Glosa の現状 | MIDI変換への影響・扱い |
|---|---|---|---|
| RCP 2.x | 元ヘッダーID、バスモード、元トラック数、音色ファイル番号、リズム割り当て、トラック種別、生のブロックサイズ、トラック後の trailer | タイトル、拍子以外の一部基本値、メモ、ユーザーSysEx、MIDIチャンネル、キーシフト、STシフト、モード、トラックイベントを保持 | 情報保持の拡張候補。バスモード・音色ファイル番号・リズム割り当て等は、現状のSMF出力でどう使うか要件確認が必要。トラック種別はノート解釈・トラック分類への影響を調べる |
| G36 / RCP 3.0 | 元ヘッダーID、著作権欄、SMPTE offset、バスモード、Locate位置、リズム割り当て、トラック種別、生のブロックサイズ、trailer | タイトル、基本テンポ・TimeBase・PlayBias、メモ、ユーザーSysEx、基本トラック情報とイベントを保持 | SMPTE offset や Locate 情報をSMFへどう反映するかは別途仕様判断。トラック種別とリズム割り当ては優先して意味を確認 |
| MCP | ヘッダーID、raw key、バスモード等 | MCP の入力形式自体を受け付けない | 今回の RCP 系更新では対象外。将来 MCP をサポートする場合に別調査 |

このコミットは主にパーサーが既知フィールドを読み取って内部オブジェクトに保持する変更であり、表中の全項目がSMF出力を変えるわけではない。Glosa は MIDI 変換に必要な情報を中心に保持する設計なので、全フィールドを無条件に移植するのではなく、変換結果・編集機能・将来の情報保持に必要な項目を選別する。

### 11.4 既存のイベント変換差分の再確認

第9.1節に記載した差分は、Glosa の現行ソースでも引き続き確認できた。

| 優先度 | 項目 | 現行 Glosa の実装 | upstream の動作 | 調査判断 |
|---|---|---|---|---|
| 高 | Yamaha 0xD1 / 0xD2 | D1をDevice、D2をParameterとして定義 | D1をParameter、D2をDeviceとして定義 | 取り違えを修正する候補。既存テストの期待値も更新する |
| 高 | BankPrg / BankPrgL | 各イベントで対応するCC#0またはCC#32の片方とProgram Changeを出力 | MSBとLSBの両方を出力し、未指定側を0にしてからProgram Change | 上流仕様に合わせる候補。BankPrgLのバイト順を含むテストが必要 |
| 高 | Key Pressure | ノート番号に `keyShift` を加えない | 通常ノートと同様に移調し、範囲外はオクターブ単位で折り返す | 移調時に対象キーがずれる差。通常ノートと同じ移調規則を検証する |
| 高 | 未知イベントのステップ時間 | switch の default で常に `st = 0` | 0xF0未満の未知イベントはステップ時間を維持し、0xF0以上は0にする | 後続イベントのタイミングが変わる。未知コマンドの境界値を含むテストを追加 |
| 高 | TrackEnd のないトラック | 明示的なTrackEndがない場合、残存ノートの終了を追加しない | トラック末尾で残存ノートを終了する | SMFにノート終了が残らない可能性。TrackEndあり／なし双方を検証 |
| 中 | 初期拍子 | RCP 2.x / RCP 3.0 の拍子フィールドをSongに保持せず、SMFへ初期Time Signatureを出さない | 有効な分子・分母を初期Time Signatureとして出力 | パーサー、内部モデル、SMF出力、テストの一体変更が必要 |
| 中 | MusicKey | ステップ時間をリセットするだけでKey Signatureを出さない | Key Signatureメタイベントを出力 | 曲中の調号情報が失われる。値の符号・長短調変換を検証 |
| 中 | KeyScan / ExternalCommand | MIDI出力に保持しない | Cue Point等のメタイベントに変換 | ノート再生以外の情報保持機能。必要性を確認して追加 |
| 要判断 | SysExの[ch] | 複数ポート時はグローバルチャンネル番号を使用 | 常にポート内の0～15を使用 | 既存のGlosaテストと互換性があるため、ポート仕様を明文化してから決定 |
| 要判断 | MIDI_CHによるポート判定 | トラックヘッダーのチャンネルのみから `_spread` を決定 | トラック内のMIDI_CHイベントも含めてポート使用状況を判定 | イベントでポートを切り替える曲のSysEx・Port metaを検証 |
| 要判断 | チャンネルOFF時のSysEx | [ch]を含まないユーザー定義SysEx等は送信可能 | チャンネルOFF時は関連SysEx処理を抑制 | Glosa側の既存テストが意図した挙動か確認。単純な上流追従はしない |
| 要判断 | 7bit範囲外データ | `Seven` により範囲外値を出力しない | upstream は検証・無視・7bitマスクを選択する仕組みを持つ | 不正値を破棄する現行方針を維持するか、互換モードを設けるか判断 |

関連する upstream 修正:
- Yamaha D1/D2: [6053785](https://github.com/shingo45endo/rcm2smf/commit/6053785946)
- 未知イベントのステップ時間: [c845e96](https://github.com/shingo45endo/rcm2smf/commit/c845e963b0)
- Bank Select: [6c48eab](https://github.com/shingo45endo/rcm2smf/commit/6c48eab557)
- Key Pressure の移調: [9b4dab3](https://github.com/shingo45endo/rcm2smf/commit/9b4dab39b7bd)
- TrackEnd がない場合のノート終了: [02bfe42](https://github.com/shingo45endo/rcm2smf/commit/02bfe424c7)
- ポートと[ch]の扱い: [3b54c73](https://github.com/shingo45endo/rcm2smf/commit/3b54c73ed8)
- チャンネルOFF時のSysEx: [0a72f0e](https://github.com/shingo45endo/rcm2smf/commit/0a72f0e55731)
- 初期拍子の判定: [bffe394](https://github.com/shingo45endo/rcm2smf/commit/bffe39441584)

### 11.5 Glosa 固有の実装で維持・回帰確認すべき点

upstreamとの差分を取り込む際、次のGlosa側の処理を不用意に失わないこと。

- ループと繰り返し小節を展開する `Unroll`、無限ループ回数設定、ネスト・連鎖・全曲合計の展開上限。
- ノート開始時のMIDIチャンネルとポートを記録し、途中でチャンネルが変わっても元の出力先へNote Offを送る処理。
- 4バイト／6バイトイベントを共通イベントへ正規化する設計。
- 不正な7bit値を出力しない現行方針（変更する場合は仕様決定が必要）。
- Glosa の複数ポート対応と、既存のSysEx [ch] 置換テスト。

これらは単純なコード同期ではなく、Glosaの既存機能・設計上の選択である。upstreamの同名処理に置き換える前に回帰テストを用意する。

### 11.6 追加調査・実装前に必要な検証

1. RCP / R36 / G36 / G18 の実ファイルを集め、ヘッダー識別・トラック境界・イベント数・終端・trailerを比較する。
2. RCP 2.x / RCP 3.0 の両方について、R36 / G18 を含むテストフィクスチャを追加する。
3. Yamaha、Bank Select、Key Pressure、未知イベント、TrackEndなし、拍子、MusicKeyについて、期待されるSMFイベント列をテストで固定する。
4. MIDI_CHイベントでポートを切り替える曲、チャンネルOFFの曲、複数ポートのSysExを実データで確認する。
5. upstreamの変更を項目単位で移植し、Glosa固有のループ処理・ノート終了・ポート処理に対する回帰テストを実行する。
6. 既知フィールドの追加は、変換出力に必要なものと情報保持目的のものを分け、内部モデルへ取り込む範囲を決定する。

### 11.7 現時点の結論と作業状態

- upstream の確認 HEAD は `e7970973908ae2e49a64754a61fb1c395279f586`。2026-12-09時点で GitHub のコミット一覧から確認した最新コミットである。
- Glosa は RCP 2.x / RCP 3.0 の2つの配置を一つの変換経路で扱う。R36 / G18 専用テストは未確認。
- イベント変換には、Yamaha D1/D2、Bank Select、Key Pressure、未知イベントの時間、TrackEndなしのノート終了など、出力に影響する差分が残っている。
- upstream HEAD の直近変更は既知ヘッダー・トラックフィールドの保持が中心。これらはすべてをSMFへ出すべきとは限らず、必要性を選別する。
- ポート／SysExの挙動など、Glosa側で意図的に異なる可能性がある部分は仕様決定を保留する。
- この節の追加調査はソースコード・コミット差分に基づく静的調査である。実ファイルによる変換比較、変更後のテスト実行、コンバーターのコード変更はまだ実施していない。

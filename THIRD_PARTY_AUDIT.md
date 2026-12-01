# THIRD-PARTY 利用状況の追加調査

- 調査対象ブランチ: `chore/update-third-party-notices`
- 調査時点のコミット: `8ed7c1e4dafb2e1ddd22105b853d8ea991057038`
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

この表はアプリケーションを構成する各プロジェクトの直接参照をまとめたものです。Avalonia の推移的依存関係など、`.csproj` から直接参照されていないパッケージは含めていません。

## 3. ソースに取り込まれた第三者由来のコード・データ

既存の `THIRD_PARTY_NOTICES.md` にある以下の記載について、参照先ファイルとの対応を確認しました。

- **rcm2smf**: `src/Glosa.Core/Rcp/RcpConverter.cs` が Recomposer 形式の実装を参照し、テンポ変換テーブルを取り込んでいる旨が記載されています。
- **tone-browser**: `src/Glosa.Core/Emulation/SoundCanvasTones.txt` が tone-browser のモデル別 JSON から生成されたデータである旨が記載されています。
- **Fluent UI System Icons**: `src/Glosa.App/Themes/Icons.axaml` のメニューアイコンのパスデータの由来が、ファイル内コメントにも明記されています。
- **Brack**: Brack は Glosa のソースに取り込まれたコードではなく、別プロジェクト／パッケージとしてビルド・参照される依存コンポーネントです。`Brack.Net.dll`、プラットフォーム別ネイティブライブラリ、ホスト実行ファイル等が公開アプリに含まれる構成があるため、ソース内取り込み素材とは区別して「公開アプリに同梱される依存関係」として扱います。Brack 内部に含まれる CLAP、VST 3 pluginterfaces、vst2sdk、r8brain-free-src、miniaudio、nlohmann/json、Windows MIDI Services などの由来は、Brack 側の通知に記載されています。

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
| rcm2smf | RcpConverter.cs の形式処理・テンポテーブルに由来 | リリースタグなし。最新コミット e797097（2026-10-31） | SemVer の更新ではなく、Glosa が利用する部分の差分を確認して個別に反映 |
| tone-browser | SoundCanvasTones.txt がモデル別 JSON から生成されたデータ | リリースタグなし。最新コミット 164fa0c（2026-10-04） | モデルデータの差分を比較し、必要なデータを再生成・反映 |

Fluent UI System Icons、rcm2smf、tone-browser は、Glosa が NuGet パッケージとして参照しているわけではありません。従って upstream の版が進んでも Glosa 側へ自動反映されるものではなく、取り込み済みファイルとの比較が必要です。

### 7.5 推移的・ネイティブ依存関係で未確定のもの

SkiaSharp / HarfBuzzSharp とそのネイティブライブラリ、ANGLE / abseil-cpp、Brack 内部の miniaudio 等は NOTICE に記載されていますが、リポジトリ内に解決済み依存バージョンを固定する lock file や公開成果物の .deps.json は確認できていません。

このため、各 upstream の最新バージョンを Glosa の現行バージョンと直接比較するのはまだ不適切です。特に Avalonia の更新で推移的依存の組み合わせも変わる可能性があるため、先に各 RID の Release publish を行い、.deps.json と実ファイルから実際の解決バージョンを採取します。その後に個々のネイティブ依存の更新要否を判断します。

### 7.6 着手順の提案

1. **Avalonia 系を 12.2.0 に揃える** — 現在の直接依存で明確な更新差分があり、UI とプラットフォーム依存に影響するため最初に行う。Avalonia.Headless も同じ変更単位で揃え、Windows / macOS / Linux のビルドとテストを行う。
2. **テストツール群を別変更で更新する** — Microsoft.NET.Test.Sdk、xUnit、runner を更新し、coverlet は互換性とカバレッジ収集を確認してから決める。アプリ本体の更新と混ぜない。
3. **各 RID の公開成果物を採取して依存バージョンを確定する** — .deps.json、DLL / SO / dylib、runtimes 以下のファイル、licenses 以下の通知を照合する。SkiaSharp / HarfBuzzSharp / Brack 内部ライブラリはこの段階で判断する。
4. **Inter・Fluent UI・rcm2smf・tone-browser の取り込み差分を確認する** — これらはパッケージ更新ではないため、必要なデータ・コードだけを個別に反映する。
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

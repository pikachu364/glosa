# THIRD-PARTY AUDIT

第三者依存関係・取り込みコードの調査文書の入口です。調査対象ごとに文書を分割し、詳細な比較・検証記録は各ファイルに集約しています。

## 調査文書

| 対象 | 文書 | 内容 |
|---|---|---|
| 全体監査 | [GENERAL.md](docs/third-party/GENERAL.md) | 直接 NuGet 依存、公開物への同梱、NOTICE、残課題 |
| Avalonia / UI assets | [AVALONIA.md](docs/third-party/AVALONIA.md) | Avalonia、Inter、Fluent UI System Icons、更新・CI検証 |
| .NET | [DOTNET.md](docs/third-party/DOTNET.md) | SDK / Runtime、.NET 11 実機確認、テストツール |
| rcm2smf | [RCM2SMF.md](docs/third-party/RCM2SMF.md) | RCP / R36 / G36 / G18 の解析・変換差分 |
| tone-browser | [TONE-BROWSER.md](docs/third-party/TONE-BROWSER.md) | SoundCanvas 音色・ドラムマップの upstream 比較 |

## 読み方・更新ルール

- 全体の依存関係と NOTICE の確認には `GENERAL.md` を参照する。
- 個別ライブラリ・取り込み元の更新判断や実装差分は、対応する個別文書を更新する。
- 新しい調査対象が増えた場合は、個別文書を追加し、この一覧へ登録する。
- 調査日、比較対象コミット、Glosa 側の対象ファイル、確認済み事項、未確認事項を各文書に記録する。
- バージョン比較の「最新」は調査日時点の値として扱い、更新推奨・互換性確認済みと混同しない。

## 現時点の注意

これらの文書はソースコード、プロジェクト設定、upstream 差分等に基づく調査記録です。公開成果物の全 RID について、依存関係・ネイティブファイル・ライセンス通知の実物照合が完了したことを意味しません。

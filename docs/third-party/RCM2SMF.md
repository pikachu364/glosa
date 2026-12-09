# rcm2smf 取り込みコードの調査

- Glosa 側: `src/Glosa.Core/Rcp/RcpConverter.cs`
- テスト: `tests/Glosa.Tests/RcpConverterTests.cs`
- テストビルダー: `tests/Glosa.Tests/RcpBuilder.cs`
- upstream: [shingo45endo/rcm2smf](https://github.com/shingo45endo/rcm2smf)
- upstream 確認 HEAD: [e7970973908ae2e49a64754a61fb1c395279f586](https://github.com/shingo45endo/rcm2smf/commit/e7970973908ae2e49a64754a61fb1c395279f586)（2026-10-31）
- Glosa の確認ソース blob: `fb7045f5cad428ee74c57c28e20c490ca01b98ea`
- 関連する全体監査: [THIRD_PARTY_AUDIT.md](../../THIRD_PARTY_AUDIT.md)

## 対象形式と実装構造

RCP / R36 / G36 / G18 を一つの RCP 系変換機能として扱う。MCP は upstream の対応対象だが、Glosa の `RcpConverter.IsRecomposer` は RCP 2.x と RCP 3.0 のシグネチャのみを受け付けるため対象外。

| Glosa 側の入口 | バイナリ配置 | イベント長 | 共通変換 |
|---|---|---:|---|
| RCP / R36 | RCP 2.x | 4 bytes | `Writer` |
| G36 / G18 | RCP 3.0 | 6 bytes | `Writer` |

RCP 2.x は `ReadRcp2`、RCP 3.0 は `ReadRcp3` で読み取り、イベントを `Event(Cmd, St, Gt, Vel, At)` に正規化する。ループ・繰り返し小節を `Unroll` で展開した後、共通の `Writer.Convert` が SMF を生成する。

テスト用 `RcpBuilder` は RCP 2.x と G36（RCP 3.0）を生成できる。一方、R36 と G18 を個別に識別・検証する専用フィクスチャは確認できていない。2つのバイナリ配置のテストと、4形式それぞれの互換性検証は区別する。

## upstream の追加フィールド

upstream HEAD `e797097` の主な変更は “Read all the known fields of RCP, G36, and MCP files”。従来読み捨てていた既知フィールドを内部に保持する。

| 形式 | upstream が追加で保持する情報 | Glosa の現状・検討 |
|---|---|---|
| RCP 2.x | 元ヘッダーID、バスモード、元トラック数、音色ファイル番号、リズム割り当て、トラック種別、生のブロックサイズ、トラック後 trailer | タイトル、メモ、ユーザーSysEx、MIDIチャンネル、キーシフト、STシフト、モード、イベント等を保持。追加フィールドは用途を選別 |
| G36 / RCP 3.0 | 元ヘッダーID、著作権欄、SMPTE offset、バスモード、Locate位置、リズム割り当て、トラック種別、生のブロックサイズ、trailer | タイトル、テンポ・TimeBase・PlayBias、メモ、ユーザーSysEx、基本トラック情報とイベントを保持。SMPTE / Locate の扱いは仕様確認が必要 |
| MCP | ヘッダーID、raw key、バスモード等 | MCP 入力を受け付けないため今回対象外 |

この変更はパーサーによる情報保持が中心で、全フィールドが SMF 出力を変えるわけではない。無条件に移植せず、変換・編集・将来の情報保持に必要な項目を選ぶ。

## イベント変換の差分

### 優先度が高い項目

| 項目 | Glosa の現状 | upstream の動作 | 評価 |
|---|---|---|---|
| Yamaha 0xD1 / 0xD2 | D1=Device、D2=Parameter | D1=Parameter、D2=Device | 解釈が逆。仕様確認後に修正候補。[6053785](https://github.com/shingo45endo/rcm2smf/commit/6053785946) |
| 未知イベントの step 時間 | **修正済み**。0xF0未満は step を維持し、0xF0以上は0 | 0xF0未満はstepを維持、0xF0以上は0 | 2026-12-09 に修正。RCP2.x / RCP3.0双方のテスト追加。[upstream](https://github.com/shingo45endo/rcm2smf/commit/c845e963b0) |
| BankPrg / BankPrgL | **修正済み**。CC#0 / CC#32 の両方を出し、イベントに含まれない側を0にしてから Program Change | MSB / LSB 両方を出し、未指定側を0 | 2026-12-09 に修正。既存テストの期待値を更新。[upstream](https://github.com/shingo45endo/rcm2smf/commit/6c48eab557) |
| Key Pressure と移調 | **修正済み**。`gt + keyShift` を適用し、0～127の範囲を検証 | 通常ノートと同様に移調し、範囲外を処理 | 2026-12-09 に修正。回帰テスト追加。[upstream](https://github.com/shingo45endo/rcm2smf/commit/9b4dab39b7bd) |
| TrackEnd がない場合 | **修正済み**。イベント列の終端で残存ノートをゲート長まで閉じる | トラック末尾で残存ノートを終了 | 2026-12-09 に修正。RCP2.x / RCP3.0双方の回帰テスト追加。[upstream](https://github.com/shingo45endo/rcm2smf/commit/02bfe424c7) |

### 仕様判断が必要な項目

| 項目 | Glosa の現状 | upstream との差・判断事項 |
|---|---|---|
| SysEx の `[ch]` | 複数ポート時はグローバルチャンネル番号（0～31） | upstream はポート内（0～15）。既存テストとポート仕様を確認。[3b54c73](https://github.com/shingo45endo/rcm2smf/commit/3b54c73ed8) |
| MIDI_CH によるポート判定 | トラックヘッダーのチャンネルから `_spread` を判定 | upstream はトラック内 MIDI_CH イベントも考慮 |
| チャンネルOFF時の SysEx | `[ch]` を含まないユーザー定義 SysEx は送信可能 | upstream はチャンネルOFF時に抑制。[0a72f0e](https://github.com/shingo45endo/rcm2smf/commit/0a72f0e55731) |
| 7bit 範囲外データ | 範囲外値を出力しない | upstream は検証・無視・7bitマスクの選択肢。[3b31ccb](https://github.com/shingo45endo/rcm2smf/commit/3b31ccbb4236) |

### その他の機能差

- **初期拍子**: upstream は RCP ヘッダーの拍子を SMF Time Signature に反映。Glosa の Song / RcpBuilder は十分に保持・検証していない。[bffe394](https://github.com/shingo45endo/rcm2smf/commit/bffe39441584)
- **MusicKey**: Glosa はステップ時間をリセットするだけ。upstream は Key Signature メタイベントを出力。
- **ExternalCommand / KeyScan**: upstream は Cue Point 等のメタイベントとして保持。Glosa は変換結果に保持しない。
- **UserPrg（0xE0）**: upstream に定義があるが Glosa は未対応。単純な Program Change と同一視できるか確認が必要。
- **追加ヘッダー情報**: バスモード、リズム割当、SMPTE offset、Locate、トラック種別、生のブロック情報等。SMF変換に必要か未確認。

## Glosa 側で維持すべき実装

- `Unroll` によるループ・繰り返し小節展開、無限ループ回数設定、ネスト・連鎖・全曲合計の展開上限。
- ノート開始時の MIDI チャンネルとポートを保持し、途中でチャンネルが変わっても元の出力先へ Note Off。
- 4-byte / 6-byte イベントを共通イベントへ正規化する設計。
- 不正な7bit値を出力しない現行方針（変更時は仕様判断）。
- 複数ポート対応と既存 SysEx `[ch]` 置換テスト。

また、Glosa の GlideSteps は upstream の gradSteps と一致。負の tick は `SmfTrack.Added` で0に補正し、ノート開始後のチャンネル変更に対する Note Off の出力先保持も既存実装にある。

## 対応方針・次の検証

1. Yamaha D1/D2、未知イベントの時間、Bank Select、Key Pressure の期待 SMF 出力を仕様と照合。
2. TrackEnd なしのノート終了を検討。同時に RCP2 のトラックサイズ・終端探索を検証。
3. 初期拍子と MusicKey のメタイベントを内部モデルの変更も含めて検討。
4. `[ch]`、ポート判定、チャンネルOFF時 SysEx、範囲外データは Glosa の仕様を明文化してから決定。
5. UserPrg、Cue Point、追加ヘッダー情報は要件が明確になった段階で検討。
6. RCP / R36 / G36 / G18 の実ファイルを用いてヘッダー識別、トラック境界、イベント数、終端、trailer を比較。
7. R36 / G18 の専用フィクスチャを追加し、イベント単位の期待 SMF と Glosa 固有機能の回帰テストを整備。
8. upstream 修正を項目単位で移植し、テストを実行する。

## 現時点の結論

## 実装・検証記録（2026-12-09）

今回、差分調査で再現性の高い不具合として確認した5点を修正した。

1. **BankPrg / BankPrgL**: CC#0 と CC#32 を常に出力し、指定されない側を0に初期化してから Program Change を送る。
2. **Key Pressure**: ノート番号にトラックの移調量を加算し、MIDIキー範囲外は出力しない。
3. **TrackEnd のないトラック**: イベント列の終端で残っているノートをそれぞれ残りゲート長の位置で終了し、SMFトラック長にも反映する。
4. **未知イベントのstep**: 0xF0未満の未知イベントはstepを維持し、0xF0以上は0にする。
5. **RCP 2.x のトラック境界**: TrackEndがなくても宣言サイズがファイル終端または妥当な次トラックヘッダーに一致する場合はサイズを優先し、後続トラックを誤って取り込まない。

追加・更新した回帰テスト：
- RCP 2.x / RCP 3.0 の双方で TrackEnd がない場合の Note Off。
- RCP 2.xでTrackEndのないトラックの後ろに別トラックが続いても、後続トラックを独立して読み取れること。
- Key Pressure にトラックの KeyShift が適用されること。
- BankPrg / BankPrgL の未指定 Bank Select 側が0になること。
- 
変更対象：
- `src/Glosa.Core/Rcp/RcpConverter.cs`
- `tests/Glosa.Tests/RcpConverterTests.cs`

**未実施**: この作業環境から .NET ビルド・テストは実行していない。また、RCP / R36 / G36 / G18 の実ファイルを用いた相互変換比較も未実施。したがって、現時点ではソース変更とテスト追加までを確認済みとし、テスト成功とは扱わない。

## 現時点の結論

upstream の差分を一括移植せず、仕様判断と Glosa 固有機能の回帰テストを維持しながら項目単位で修正する。残る優先項目は Yamaha D1/D2 の意味の一次資料照合、SysEx `[ch]` と MIDI_CH によるポート判定、64KB超のRCP2.xトラック実データ検証、初期拍子・MusicKey、R36/G18の実ファイル検証。

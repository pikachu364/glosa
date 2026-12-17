# rcm2smf upstream 差分の取り込み調査

- 対象リポジトリ: `pikachu364/glosa`
- 調査ブランチ: `test/rcm2smf-upstream-d1-d2`（`main` 起点）
- 比較元: [shingo45endo/rcm2smf](https://github.com/shingo45endo/rcm2smf)
- Glosa の比較対象: `src/Glosa.Core/Rcp/RcpConverter.cs`、`tests/Glosa.Tests/RcpConverterTests.cs`、`tests/Glosa.Tests/RcpBuilder.cs`
- 既存監査記録: [THIRD_PARTY_AUDIT.md §9.1](https://github.com/pikachu364/glosa/blob/sync/deps-localpath-validation-third-party-notices/THIRD_PARTY_AUDIT.md)
- 状態: **調査中。コード変更・テスト期待値変更は未実施。**

## 1. 調査目的と範囲

既存監査記録 §9.1 に列挙された rcm2smf の実装差分について、upstream の変更コミットと Glosa の現行実装・テストを照合し、取り込み可否を判断する。

この記録では、差分を次のように区別する。

- **実装上の欠落・不具合候補**: upstream の変更が Glosa の変換結果を改善する可能性が高いもの。
- **仕様・互換性の判断が必要**: Glosa の現行テストが意図的な挙動を固定している、または変換仕様の根拠確認が必要なもの。
- **機能差**: upstream にあるが Glosa の内部モデル・出力機能に存在しないもの。
- **同等実装あり**: 現時点で取り込み不要と考えられるもの。

rcm2smf の JavaScript 実装をそのままコピーするのではなく、動作・境界条件を C# に移植する前提で評価する。upstream の設定オプションの有無も含め、単純なコード差分だけで採否を決めない。

## 2. upstream の修正コミットを確認した結果

### 2.1 Yamaha D1 / D2 の役割入れ替え

- upstream: [6053785946847cd2b1b423912fab138b401d3b9b](https://github.com/shingo45endo/rcm2smf/commit/6053785946847cd2b1b423912fab138b401d3b9b)
- コミット内容: `EVENT_RCP` とイベント表示定義の双方で、D1 を `YamPara`、D2 を `YamDev` に変更。
- Glosa 現状: `Cmd.YamahaDevice = 0xD1`、`Cmd.YamahaParameter = 0xD2`。D1 を device/model state、D2 を Yamaha parameter SysEx として扱う。
- Glosa のテスト: `AYamahaParameterGoesToAnXgModuleUntilTheTrackSaysOtherwise` は `new RcpBuilder()` を使い、D1=device、D2=parameter を期待している。G36 fixture ではない。
- `RcpBuilder` 自体は `new RcpBuilder(g36: true)` をサポートするが、現行 Yamaha D1/D2 テストは G36 で同じ意味になることを検証していない。

**暫定評価: 最優先の修正候補。ただし RCP3/G36 の実データでの確認を追加する。**

upstream の定義は明確に反転している。G36 は rcm2smf 内で RCP と同じ `EVENT_RCP` を使うため、G36 専用の D1/D2 swap があるという根拠は現時点で見つかっていない。一方、upstream の定義だけで外部 RCP/G36 仕様の最終証明とせず、既知ファイル・Recomposer 側の独立資料と照合する。

### 2.2 未知イベントの Step Time

- upstream: [c845e963b0ceb17bb0cbce3c233bf787af2c6b9a](https://github.com/shingo45endo/rcm2smf/commit/c845e963b0ceb17bb0cbce3c233bf787af2c6b9a)
- 変更: 未知イベントでも command が F0 未満なら step time を保持し、F0 以上の場合だけ 0 にする。
- Glosa 現状: 未知イベントは Unroll で通常イベントとして保持されるが、Convert の default 分岐で `st = 0` にする。

**暫定評価: 取り込み候補。** 未知イベントを読み飛ばす場合でも、イベントレコードに含まれる step time を時間軸から消してよいとは限らない。F0 以上の制御・終端系イベントと F0 未満のイベントを分ける upstream の条件を再現するテストが必要。

### 2.3 BankPrg / BankPrgL の Bank Select

- upstream: [6c48eab5579fb3a88446714efb3c265f1e7e9cb5](https://github.com/shingo45endo/rcm2smf/commit/6c48eab5579fb3a88446714efb3c265f1e7e9cb5)
- 変更: BankPrg は CC#0=bank value、CC#32=0、Program Change の順。BankPrgL は CC#0=0、CC#32=bank value、Program Change の順。
- Glosa 現状: E2 (BankProgram) は CC#0 のみ、E1 (BankProgramLsb) は CC#32 のみを送信し、その後 Program Change を送信。
- 現行テスト `PressureAndProgramsGoToTheTracksChannel` は E1 で CC#32 と Program Change の2イベントを期待する。E2 の対称ケースや両方の CC を含む期待値は未確認。

**暫定評価: 取り込み候補。** Bank Select の MSB/LSB を対で送信するという upstream の説明と、公式プレイヤーの挙動を根拠としている。Glosa の出力差分を明示するテストを追加する。

### 2.4 Key Pressure と移調

- upstream: [9b4dab39b7bd53e8b816f237c15fa98954076a8b](https://github.com/shingo45endo/rcm2smf/commit/9b4dab39b7bd53e8b816f237c15fa98954076a8b)
- 変更: Poly Key Pressure の note number に keyShift を加え、範囲外の場合は 12 半音単位で折り返す `foldNoteNo` を使う。
- Glosa 現状: `Cmd.KeyPressure` は `gt` をそのまま Polyphonic Key Pressure の note number として出力し、track/song の keyShift を適用しない。
- Glosa の通常ノートは keyShift を適用し、結果が 0～127 を外れる場合はノートを出力しない。したがって upstream の「オクターブ折り返し」は通常ノートと同一の境界処理ではない。

**暫定評価: 要仕様確認のうえ取り込み候補。** 少なくとも Pressure の対象キーが移調後のノート番号とずれる問題は検証対象。折り返し方式は通常ノートの範囲外処理と異なるため、Recomposer 公式プレイヤーの動作・実ファイルで確認してから採用する。

### 2.5 TrackEnd がないトラックの残存ノート終了

- upstream: [02bfe424c7de2c971d7c50f7fc2238c22ce970e5](https://github.com/shingo45endo/rcm2smf/commit/02bfe424c7de2c971d7c50f7fc2238c22ce970e5)
- 変更: TrackEnd イベントがないままイベント列が終わった場合、残っている note gate を使って Note Off を出し、トラック終端時刻を延長する。
- Glosa 現状: 明示的な TrackEnd では `st = Math.Max(0, gates.Max())` として gate を消化できる。一方、イベント列が TrackEnd なしで終わる場合は foreach を抜け、その後の残存 gate を閉じる処理がない。
- upstream の変更は「TrackEnd が存在する場合の処理を置き換える」ものではなく、「明示的な終端イベントがない場合の後処理」を追加するもの。

**暫定評価: 取り込み候補。** RCP2 の track size / end mark 探索、G36 の track size と併せて、ファイル末尾・次トラック境界を誤認しないことをテストする。

### 2.6 ポート判定と SysEx の [ch] 置換

- upstream: [3b54c73ed8f3d4cce4b641ed307a316e190473df](https://github.com/shingo45endo/rcm2smf/commit/3b54c73ed8f3d4cce4b641ed307a316e190473df)
- 変更:
  - 単一ポート／複数ポートの判定に、トラックヘッダーだけでなく MIDI_CH イベントも含める。
  - [ch] 置換はポート内の channel number (0～15) を使う。
  - 単一ポートの曲では不要な MIDI Port meta event を追加しない。
- Glosa 現状:
  - `_spread` はトラックヘッダーの `MidiCh` だけから計算し、イベント列中の MidiChannel 変更を集計しない。
  - 複数ポート時の [ch] には `midiCh` (0～31) を渡す。既存テスト `OnASongSpreadOverPortsTheChannelInAnExclusiveCountsAcrossThem` は 0～31 の通し番号を期待する。
  - MIDI_CH イベントで port が変わったときに Port meta event を追加する。

**暫定評価: Glosa の仕様判断が必要。** upstream と Glosa の既存テストが異なる出力を明示的に期待している。既存テストを機械的に書き換えず、[ch] がポート内番号か全ポート通し番号かを Glosa の仕様として決める。MIDI_CH イベントを含むポート使用判定は独立して検証する。

### 2.7 Channel OFF トラックの SysEx

- upstream: [0a72f0e5573162fe284a27ae5308975894b9ca8a](https://github.com/shingo45endo/rcm2smf/commit/0a72f0e5573162fe284a27ae5308975894b9ca8a)
- 変更: MIDI channel が OFF の場合、ユーザー定義 SysEx、Track Exclusive、Roland/Yamaha parameter 系イベント等の送信・状態更新を抑止する。
- Glosa 現状: User Exclusive / Track Exclusive は channel が OFF でもテンプレートに [ch] がなければ出力し得る。Roland/Yamaha Base・Device・Parameter も channel OFF を条件にしていない。通常の channel voice event は channel が OFF なら出力しない。
- Glosa の既存テスト `AnExclusiveOnATrackWithNoChannelIsSentUnlessItNamesTheChannel` は、channel OFF トラックでも [ch] を含まないユーザー SysExを送信する挙動を明示的に期待している。

**暫定評価: Glosa の仕様判断が必要。** 既存テストが意図的な挙動を固定している。SysEx は MIDI channel voice message ではないため、channel OFF が SysEx 全般を禁止する仕様かどうかを別途決める必要がある。upstream に合わせる場合も、既存のユーザー定義 SysEx の互換性を評価する。

### 2.8 7-bit 範囲外データの扱い

- upstream: [3b31ccbb4236e159d2c9dc15ca7614fb9f1077c2](https://github.com/shingo45endo/rcm2smf/commit/3b31ccbb4236e159d2c9dc15ca7614fb9f1077c2)
- 変更: `ignoreOutOfRange` 設定が有効な場合、範囲外値を 7-bit mask して警告し、イベントを維持する。設定が無効な場合は従来どおりエラーにする。ノート velocity が mask 後に 0 になった場合は Note On を出さない。
- Glosa 現状: `Seven(...)` が false の場合、該当 MIDI / SysEx イベントを出力しない。変換全体を止めずイベント単位で破棄する設計。

**暫定評価: Glosa のエラー処理ポリシー判断が必要。** upstream の変更は常時 mask する仕様ではなく、設定に依存する。Glosa に同等の設定がない状態で mask を導入すると、壊れた入力を別の有効値に変えてしまう。現行の破棄方針を維持するか、strict / permissive の選択肢を設けるかを決める。

## 3. §9.1に記載された機能差

以下は単一コミットの小さな修正ではなく、Glosa の内部モデルや SMF 出力機能に関係する。

| 項目 | Glosa 現状の確認 | 暫定評価 |
|---|---|---|
| RCP ヘッダーの初期拍子 | Song に拍子分子・分母を保持せず、SMF conductor track に Time Signature meta event を出力していない | 機能追加候補。RCP2/G36 のヘッダー位置・既定値を確認してモデルから追加 |
| MusicKey | 現状は step time を 0 にするだけで Key Signature meta event を出力しない | 機能追加候補。イベント値の意味と SMF key signature への変換規則を確認 |
| ExternalCommand / KeyScan | 変換結果にメタ情報として保持していない | 情報保持の要件次第。通常の演奏イベントとは分ける |
| UserPrg (0xE0) | 現行 Cmd 定義・変換 switch に専用処理がない | イベントの意味を確認するまで Program Change と同一視しない |
| 追加ヘッダー情報（bus mode、rhythm assign、SMPTE offset、locate 等） | Song 内に対応する保持フィールドが見当たらない | MIDI 変換に必要な情報かを個別判断。直ちに全項目を移植しない |

## 4. Glosa に同等処理があると監査記録で判断された項目

既存監査記録 §9.1 では次の項目を同等実装ありとしている。今回の差分取り込み対象からは一旦除外し、必要になった場合のみテストで再確認する。

- テンポ変換テーブル（GlideSteps / upstream gradSteps）
- 負の tick の 0 補正
- ノート開始時の channel / port を保持して Note Off を同じ場所へ出す処理

## 5. 現時点の総合分類

| 分類 | 対象 |
|---|---|
| 優先して具体的なテストを作る | D1/D2、未知イベント Step Time、BankPrg/BankPrgL、TrackEnd なしの残存ノート |
| 仕様根拠を確認してから判断 | Key Pressure の移調・オクターブ折り返し |
| Glosa の既存仕様を明文化してから判断 | [ch] / Port 判定、Channel OFF 時の SysEx、7-bit 範囲外データ |
| 機能追加として別タスク化 | Time Signature、MusicKey、ExternalCommand / KeyScan、UserPrg、追加ヘッダー情報 |
| 同等実装ありとして保留 | テンポ変換テーブル、負の tick 補正、Note Off の channel / port 保持 |

## 6. 次の調査・検証手順

1. D1/D2 について、RCP2 と G36 の双方で同じイベント列を作り、D0/D1/D2/D3 の state 更新と出力 SysEx byte 列をテストする。
2. Recomposer 98 の独立解析資料および実際の RCP/G36 ファイルを照合し、D1/D2 の意味を upstream とは別の根拠でも確認する。
3. 未知イベント Step Time、Bank Select、TrackEnd なしの Note Off について、最小 fixture を追加し、upstream の出力と比較する。
4. Key Pressure の折り返し規則を実機・公式プレイヤーの挙動、または信頼できる既知ファイルで確認する。
5. [ch]、Channel OFF SysEx、範囲外データは、現行テストが表す Glosa の仕様意図を確認して採否を決める。
6. 機能差は小修正に混ぜず、必要なものを独立した設計・テスト課題にする。

## 7. 調査上の制約・未確認事項

- 現時点の確認は GitHub 上のソース、upstream commit diff、Glosa の現行実装・テストによる静的調査。
- 実際の RCP / G36 ファイルを用いた rcm2smf と Glosa のバイト単位比較は未実施。
- Recomposer の全バージョンで同じイベント定義であることは未証明。
- D1/D2 の現行テストは RCP2 fixture であり、G36 の回帰テストが必要。
- ここに記載した暫定評価は、実データ・テスト実行後に更新する。


## 8. D1/D2 に関する独立資料

ユーザー提供の Recomposer 98 解析資料:

- [Yamaha D1/D2 Recomposer 98 V3 調査ログ](https://github.com/pikachu364/S-MU2000-private-data/blob/analysis/recomposer95-disasm/報告書/Yamaha_D1_D2_Recomposer98_V3/ログ/README.md)

同資料の内部イベントハンドラー解析では、D2 が device/model pair を保持し、D1 が checksum 付き Yamaha parameter serializer を呼び出す構造が報告されている。これは rcm2smf の D1=YamPara / D2=YamDev と整合する独立の傍証である。

ただし、同資料自身が留保しているとおり、Recomposer 98 内部イベント ID と外部 RCP/G36 のイベント ID が同一であること、また読み書き双方で同じ対応であることはまだ確定していない。したがって、D1/D2 の判断根拠は「upstream のイベント定義と Recomposer 98 の内部解析が一致する」であり、外部ファイル仕様の完全な証明とは区別する。


## 9. D1/D2 のイベント経路を追加確認（2026-12-17）

### 9.1 upstream の修正コミット差分

upstream の修正コミット [6053785](https://github.com/shingo45endo/rcm2smf/commit/6053785946847cd2b1b423912fab138b401d3b9b) の差分を確認した。変更は説明コメントだけではなく、RCP イベント表 `EVENT_RCP` とイベント表示用の定義の両方で、次の対応を入れ替えている。

| RCP event ID | 修正後の upstream 定義 | Glosa 現行定義 |
|---|---|---|
| D0 | YamBase | YamahaBase |
| D1 | YamPara | YamahaDevice |
| D2 | YamDev | YamahaParameter |
| D3 | XGPara | XgParameter |

したがって、Glosa の D1/D2 は upstream と逆である。コミットの実行時効果は、`convertRcmToSeq` の switch が `EVENT_RCP` の定義値を使っているため、イベントID D1/D2 の意味そのものが逆になること。

### 9.2 G36 でもイベント ID は入れ替わらない

upstream の `parseRcm` は RCP2 の `parseRcp`、G36 の `parseG36` を別々に試す。G36 は `header.isG = true` を設定し、イベントレコードを6バイト単位で読む。

その後の `extractEvents` は MCP 以外では共通の `EVENT_RCP` を選択する。6バイトレコードの `convertEvent6byte` は概ね次の並べ替えを行い、先頭の command byte（D1/D2 を含む）はそのまま保持する。

- command: byte 0
- step time: byte 2 + byte 3 の上位バイト
- gate time: byte 4 + byte 5 の上位バイト
- velocity: byte 1

つまり、確認した upstream 実装には G36 だけ D1/D2 を逆転させる分岐がない。G36 も RCP と同じ D1=YamPara / D2=YamDev として変換される。これは upstream 実装の事実であり、外部仕様書による独立証明とは区別する。

参照: [upstream rcm_converter.js（確認したコミット）](https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_converter.js)

### 9.3 Glosa の既存テストが現在保証しているもの

Glosa の `AYamahaParameterGoesToAnXgModuleUntilTheTrackSaysOtherwise` は `new RcpBuilder()` を使っており、RCP2 の4バイトイベントを検証している。テスト内では D1 を device/model、D2 を Yamaha parameter として使用しているため、現行の Glosa 定義に沿ったテストであり、upstream の修正後定義とは不一致である。

一方、`RcpBuilder(g36: true)` は6バイト形式を生成できるが、確認した D1/D2 テストは G36 を対象にしていない。したがって現時点で、Glosa の G36 における D1/D2 解釈を回帰テストで保証しているとはいえない。

### 9.4 出力バイト列を使った識別テスト案（未実装）

イベントの役割を区別するには、D0/D1/D2/D3 を単独で見るだけでなく、状態設定と出力イベントを組み合わせ、生成 SysEx の値・checksum の位置で判定する。

| 順序 | イベント | 値 | 期待する役割（upstream 解釈） |
|---:|---|---|---|
| 1 | D0 | 02 01 | Yamaha base address = 02 01 |
| 2 | D2 | 11 4C | Yamaha device/model = 11 4C |
| 3 | D1 | 00 05 | checksum 付き Yamaha parameter 出力 |
| 4 | D3 | 40 7F | checksum なし XG parameter 出力 |

この組み合わせで期待する SysEx は次のとおり。D1 の checksum は upstream の serializer が計算するため、入力値だけから単純転記せず、生成結果を比較する。

- D1: `F0 43 11 4C 02 01 00 05 78 F7`
- D3: `F0 43 11 4C 02 01 40 7F F7`

これはテスト設計案であり、まだ Glosa のコード・テストは変更していない。また、実機または公式プレイヤーの出力との照合も未実施。

### 9.5 現段階の結論

- **確認済み:** upstream の RCP イベント表は D1=YamPara / D2=YamDev。
- **確認済み:** upstream の G36 パーサーも同じ RCP イベント表を使い、6バイト変換でも command byte は保持される。
- **確認済み:** Glosa の現行定義と既存 D1/D2 テストは逆の意味付けで、既存テストは RCP2 のみ。
- **未確認:** Recomposer の全バージョン・全書き出し経路で D1/D2 が同じ意味か、実ファイルや公式プレイヤーでの照合。
- **次の検証:** 同じイベント列を RCP2 と G36 の両方で生成し、Glosa と upstream の SMF SysEx をバイト単位で比較する。実装変更はその結果とユーザー承認の後に行う。


## 10. 主要な変換差分のコード照合（2026-12-17）

upstream の各修正コミット差分と、Glosa の現在の Writer 実装を対応付けて再確認した。以下は静的コード照合であり、実ファイルによる出力比較やテスト実行の結果ではない。

### 10.1 未知イベントの Step Time

upstream [c845e96](https://github.com/shingo45endo/rcm2smf/commit/c845e963b0ceb17bb0cbce3c233bf787af2c6b9a) は、未知イベントでも command が `0xF0` 未満なら Step Time を保持する。イベントが `0xF0` 以上の場合に限り `st=0` とする。

Glosa の現行 Writer は、未知イベントを Unrolled に保持した後、Writer 側で未知コマンドをどう処理するかの確認が必要。既存コードの Unrolled default がイベントを捨てずに格納することだけでは、最終 SMF の時刻加算が保証されない。次の確認対象は Writer のイベント switch の default と、その直後の時刻更新処理である。

### 10.2 BankPrg / BankPrgL

upstream [6c48eab](https://github.com/shingo45endo/rcm2smf/commit/6c48eab5579fb3a88446714efb3c265f1e7e9cb5) は、両イベントとも Program Change の前に CC#0 と CC#32 の両方を送る。

- BankPrg: CC#0 = vel、CC#32 = 0、Program = gt
- BankPrgL: CC#0 = 0、CC#32 = vel、Program = gt

Glosa は現在、BankPrg と BankPrgL を同じ分岐で処理し、該当する CC を片方だけ出力してから Program Change を送る。これは upstream と明確な出力差がある。既存 MIDI 機器との互換性を含め、両イベントの期待出力を分けたテスト候補とする。

### 10.3 Key Pressure の移調

upstream [9b4dab3](https://github.com/shingo45endo/rcm2smf/commit/9b4dab39b7bd53e8b816f237c15fa98954076a8) は Polyphonic Key Pressure の note number に track の keyShift を加え、範囲外の場合はオクターブ単位で折り返す。

Glosa の現行 Writer は Key Pressure の note number に keyShift を適用せず、そのまま出力する。したがって差分は「折り返し方」だけではなく、通常範囲内でも移調が適用されるかどうかに及ぶ。仕様根拠を追加確認したうえで、通常範囲内の移調と上下限を超える場合の折り返しを分けて検証する。

### 10.4 TrackEnd がない場合のノート終了

upstream [02bfe42](https://github.com/shingo45endo/rcm2smf/commit/02bfe424c7de2c971d7c50f7fc2238c22ce970e5) は、イベント列を処理し終えた後にも残っているノートを、残り Gate Time に従って Note Off し、SMF の End of Track を後ろへ延ばす。

Glosa は明示的な TrackEnd を処理する分岐を持つが、イベント列が TrackEnd なしで終わった場合に、Writer のループ後で残存ノートを閉じる処理は確認できていない。よって upstream と同種の欠落が起きる可能性が高い。通常の TrackEnd があるケースと、TrackEnd が欠落したケースを分離したテスト候補とする。

### 10.5 優先順位の更新

このコード照合に基づき、実装差が具体的に確認できた項目を次のように整理する。

1. D1/D2: イベント ID の解釈が逆。RCP2 と G36 の両形式での確認が必要。
2. BankPrg / BankPrgL: Bank Select の2 CC 出力が不足。
3. Key Pressure: keyShift が適用されていない。折り返し方針は別途根拠確認。
4. TrackEnd 欠落: ループ後の残存ノート終了処理が見当たらない。
5. Unknown event Step Time: Writer 側の未知イベント処理と時刻更新を追加確認する。

この優先順位は実装差の確認度に基づくもので、修正採用の承認や仕様判断を意味しない。


## 11. Unknown event の Step Time と既存テストの再確認（2026-12-17）

### 11.1 Glosa 側の時刻処理を確定

Writer の `Convert` を追跡した結果、未知コマンドは switch の `default` で `st = 0` にされ、その後の共通処理でノート Gate の減算と `now += st` が実行される。したがって未知コマンドの Step Time は実際に失われる。

upstream の `rcm_converter.js` は default 分岐で、command が `0xF0` 以上の場合にだけ `st=0` とし、`0x80～0xEF` の未知コマンドでは Step Time を残す。これにより、未知コマンドの後に続くイベントの tick が Glosa と upstream で異なる場合がある。

### 11.2 既存テストが現在の挙動を固定している

Glosa の既存テスト `ACommandRecomposerDoesNotDefineSendsNothingAndTakesNoTime` は、`0xC4` を Step Time 48 で挿入し、その後の Note On が tick 0 であることを期待している。

upstream のイベント表を形式別に再確認したところ、先の「0xC4 は CMU_800」という説明は誤りだった。RCP 用 `EVENT_RCP` では `0xC4` は定義されておらず、default（未知イベント）に入る。MCP 用 `EVENT_MCP` では `CMU_800` は `0xF9` だが、RCP/G36 変換では `EVENT_RCP` が選択されるため、この対応を RCP の `0xC4` に当てはめてはいけない。したがって RCP の `0xC4` は upstream でも未知イベントであり、コミット `c845e96` の変更により Step Time が保持される。Glosa は `0xC4` を default で `st=0` にするため、既存テストは upstream と異なる時刻ポリシーを明示的に固定している。

この差は「未知イベントを何も出力しない」ことと「未知イベントの Step Time を進めない」ことを同じ扱いにしている点にある。イベントの MIDI 出力を抑制しても、時間を進めるかどうかは別の判断として扱う必要がある。

### 11.3 既存テスト範囲の確認

- `PressureAndProgramsGoToTheTracksChannel` は RCP2/G36 の両方をパラメータ化しているが、Key Pressure の keyShift 非適用や Bank Select のMSB/LSB両方出力を検証していない。
- 同テストは BankPrgL（E1）のみを使い、CC#32 と Program Change のみを期待する。upstream の期待値（CC#0=0、CC#32=vel、Program Change）との差を直接検証する新テストが必要。
- `AValuePastSevenBitsSendsNothingButStillTakesItsStep` は 7-bit 範囲外の値でもイベントの Step Time は進むことを確認している。これは「イベント値が無効」と「イベント自体が未知」を区別する参考になる。
- テストソース内に明示的な TrackEnd 欠落ケースは見当たらない。
- リポジトリの追跡ファイル一覧に .RCP/.G36 の実データ fixture は見当たらず、現行テストは `RcpBuilder` による合成ファイルを使っている。`RcpBuilder(g36: true)` は G36 の6バイトイベントを生成できる。

### 11.4 次の検証候補

1. 未知コマンド（例: upstream でも未定義の 0xA? / 0xB? 等、定義表を再照合して選定）を Step Time 付きで挿入し、後続 Note On の tick を比較する。
2. 0xC4（CMU_800）については「未サポートだが認識済みイベント」として別ケースにし、upstream の Step Time 保持と Glosa の現行動作を比較する。
3. 同じケースを RCP2 と G36 で作り、G36 の16-bit Step Time でも差が再現するかを確認する。
4. TrackEnd のない最終ノートについて、最後のイベントの Step Time と Gate Time の組み合わせを変え、Note Off の有無と tick を明示的に比較する。

### 11.5 訂正・精密化

前節 10.1 では「Writer 側の未知イベント処理と時刻更新を追加確認」としていたが、この追跡で Glosa が未知コマンドの Step Time をゼロにすることまで確認できた。したがって本項で差分を確定する。なお upstream の「未知イベント」処理と `CMU_800` の個別処理は区別する。


### 11.6 upstream イベント表の形式差に関する訂正

追加で `EVENT_MCP` と `EVENT_RCP` の定義を照合した。CMU_800（`0xF9`）は `EVENT_MCP` 側の定義であり、RCP/G36 の変換では `EVENT_RCP` を使う。RCP/G36 の `0xC4` は定義表に存在せず、未知イベントとして default に入る。よって Glosa の既存 `0xC4` テストと upstream の未知イベント修正は、同じイベントIDを比較している。前項の記述をこの内容に訂正する。


## 12. RCP2 / G36 の最小テストデータ生成経路を確認（2026-12-17）

### 12.1 RcpBuilder のレコード配置

tests/Glosa.Tests/RcpBuilder.cs を読み、テスト用ファイルの実際のバイト配置を確認した。

| 項目 | RCP2 | G36 |
|---|---|---|
| ヘッダー長 | 0x586 | 0xC98 |
| トラックヘッダー長 | 44 byte | 46 byte |
| トラックサイズ | 先頭2 byte、little-endian UInt16 | 先頭4 byte、little-endian UInt32 |
| イベント長 | 4 byte | 6 byte |
| イベントの並び | command, ST, GT, velocity | command, velocity, ST low/high, GT low/high |
| トラックサイズの範囲 | header + body | header + body |

G36 のイベントは BuildG36() で [cmd, vel, stLo, stHi, gtLo, gtHi] として直列化される。upstream の convertEvent6byte() は command byte を維持し、ST/GT を little-endian 16-bit として読み、velocity を末尾に戻す。したがって D1/D2 の識別テストを RCP2/G36 で同じ意味のイベント列として作るための生成経路は既存 Builder に存在する。

### 12.2 終端イベントを省略したテスト fixture は生成可能

RcpTrack.End() は 0xFE を追加するだけであり、BuildRcp() / BuildG36() は各トラックの Items を順番に直列化している。したがって .End() を呼ばない fixture 自体は生成でき、トラックサイズに含まれるイベント列がそこで終わる構造になる。

これは upstream の「TrackEnd がない場合の残存 Note Off」処理を検証する最小ケースを作れることを示す。ただし、Glosa の parser がそのような終端をどのように受け取るか、変換結果がどうなるかはテスト未実行であり、別途確認が必要。

### 12.3 未知イベント 0xC4 は RCP2/G36 共通の比較ケース

upstream EVENT_RCP では C0～C3、C5～CF が定義され、C4 は定義されていない。convertRcmToSeq のデバイス SysEx 分岐も C0～CF のうち C4 を明示的に除外している。従って C4 は RCP/G36 のイベント表における未定義 ID として default 処理へ進む。

一方、MCP の別イベント表 EVENT_MCP では CMU-800 が F9 と定義されている。RCP/G36 は EVENT_RCP を使うため、MCP の CMU-800 定義を RCP/G36 の C4 に当てはめてはならない。

upstream の変換 default は cmd >= 0xF0 の場合だけ st = 0 にし、F0 未満の未知イベントでは ST を維持する。従って C4 / ST=48 / 次の Note On という既存ケースでは、upstream の次ノート tick は 48 になる。一方、Glosa の現行テストは tick 0 を期待する。これは同一入力に対する明確な差分である。

### 12.4 既存テストのカバレッジと未実施のテスト案

確認した既存テストでは次の状況だった。

- PressureAndProgramsGoToTheTracksChannel(bool g36) は RCP2/G36 両方で実行されるが、BankPrgL (E1) のみを使い、CC#32 と Program Change の2イベントを期待する。
- BankPrg (E2) の MSB ケース、MSB/LSB の両方を送る期待値は未確認。
- Key Pressure の既存ケースは keyShift=0 であり、移調時の差分を検出しない。
- Yamaha D1/D2 の既存ケースは new RcpBuilder() のみで、G36 の同等ケースはない。
- RcpBuilder は G36 の 6-byte record と RCP2 の 4-byte record を生成できるため、これらの差分を追加コードなしでテストケース化できる。

今後の最小マトリクス案:

1. D0/D2/D1/D3 の順で Yamaha base/device/parameter/XG parameter を設定・出力し、SysEx の全 byte を比較する（RCP2 と G36 の両方）。
2. C4 の ST=48 の後に Note On を置き、tick 48 になるかを比較する（RCP2 と G36 の両方）。
3. .End() を省略し、Gate の残る Note On の Note Off とトラック終端 tick を比較する。
4. E2 と E1 をそれぞれ単独・連続で置き、CC#0 / CC#32 / Program Change の順序と値を比較する。
5. KeyShift を設定した Key Pressure で、upstream の移調・折り返し規則と Glosa の通常ノート処理の差を分離して検証する。

上記はテスト設計であり、まだ実装・テスト実行はしていない。

### 12.5 この段階の確認結果

- **確認済み:** RcpBuilder は RCP2/G36 の双方で、テスト対象の最小イベント列を生成できる。
- **確認済み:** G36 の command byte はイベント先頭に残り、ST/GT/velocity の並びだけが RCP2 と異なる。
- **確認済み:** TrackEnd を含めないファイルを Builder で生成可能。
- **確認済み:** RCP/G36 の C4 は upstream イベント表に未定義で、F0 未満の未知イベントとして ST を保持する。
- **未確認:** 上記 fixture を実際に Glosa parser/converter に通した際の挙動、および upstream との SMF byte-level 差分。
- **未実施:** 製品コード・テストコードの変更、テスト実行、実機・公式プレイヤーでの確認。


## 13. TrackEnd 欠落 fixture と parser の形式差（2026-12-17）

### 13.1 RCP2 parser の終端再探索

Glosa `RcpConverter.ReadRcp2` と upstream `parseRcp` を照合した。両者とも、トラックサイズから求めた範囲の最終イベント command が `0xFE` または `0xFF` でなければ、トラックヘッダー直後からイベント長単位で走査し、最初の `0xFE` / `0xFF` を含む位置までをトラック終端として扱う。upstream はその実測範囲で size を再計算し、Glosa も同様に end を更新する。

この処理は本来、RCP2 のサイズ欄がオーバーフローした長大トラック等への対応である。TrackEnd を省略した合成 fixture を複数トラックで作ると、後続トラックのデータ中に現れる `0xFE` / `0xFF` まで最初のトラックが取り込む可能性がある。従って RCP2 の TrackEnd 欠落テストは、まず単一トラックに限定し、後続トラック境界を含むケースは別の parser 境界テストとして扱う。

### 13.2 G36 parser はトラックサイズをそのまま使う

Glosa `RcpConverter.ReadRcp3` と upstream `parseG36` は、G36 の UInt32 track size を検証した後、そのサイズで区切られたイベント領域だけを読み取る。RCP2 のように `0xFE` / `0xFF` を探してトラック末尾を再探索する処理は確認できない。

従って G36 では `RcpBuilder(g36: true)` が記録した track size の範囲内にあるイベントだけが対象となる。`.End()` を省略した単一トラック fixture は、Gate が残るイベント列をそのまま converter に渡す目的に適している。

### 13.3 TrackEnd 欠落テストの設計を修正

先の第12節のテスト案を次のように具体化する。

1. RCP2 と G36 を別々に単一トラックで生成し、最後の Note On に Gate を残したまま `.End()` を省略する。
2. Glosa parser が読み取ったイベント数・最後のイベント command が想定どおりであることを先に確認する。
3. converter の出力で Note Off tick と End of Track tick を確認する。
4. 複数トラックで TrackEnd を省略するケースは、RCP2 の終端再探索が後続トラックを巻き込む可能性があるため、別 fixture とし、parser の仕様・安全性を確認する。
5. upstream も同じ入力を読むため、RCP2 の再探索動作を Glosa 固有の差分と誤認しないよう、両 parser の入力イベント列自体を照合する。

### 13.4 確認結果

- **確認済み:** Glosa と upstream の RCP2 parser は、サイズ欄末尾に EOT がない場合に FE/FF を探索して読み取り範囲を再計算する。
- **確認済み:** Glosa と upstream の G36 parser は track size の範囲をそのまま読む。
- **設計上の注意:** TrackEnd 欠落の変換テストは、まず RCP2/G36 それぞれ単一トラックで行う。
- **未確認:** TrackEnd 欠落を含む複数トラック RCP2 の実ファイルで、実際にどのような境界問題が起きるか。
- **未実施:** コード・テスト変更、テスト実行、実データ比較。


## 14. BankPrg / BankPrgL と Polyphonic Key Pressure の出力差（2026-12-17）

### 14.1 BankPrg / BankPrgL のイベント ID と upstream 出力

upstream の `EVENT_RCP` は `BankPrgL=0xE1`、`BankPrg=0xE2` と定義する。upstream の変換処理は、どちらも Program Change の直前に Bank Select の MSB/LSB 2つの Control Change を送る。

| RCP イベント | CC#0 (MSB) | CC#32 (LSB) | Program Change |
|---|---:|---:|---:|
| BankPrg (E2) | vel | 0 | gt |
| BankPrgL (E1) | 0 | vel | gt |

Glosa は `Cmd.BankProgram or Cmd.BankProgramLsb` の共通分岐で、E2 なら CC#0 のみ、E1 なら CC#32 のみを出し、その後 Program Change を送る。従って両方のイベントで、upstream が常に出すもう一方の Bank Select CC が欠ける。これは RCP2/G36 の入力 byte layout 差ではなく、共通 Writer の出力ポリシー差である。

### 14.2 既存テストが保証する範囲

既存テスト `ControllersAndProgramsAreSent` は RCP2 の E2 について CC#0 と Program Change のみを期待する。`PressureAndProgramsGoToTheTracksChannel(bool g36)` は `[Theory]` で RCP2/G36 の両方を実行し、E1 について CC#32 と Program Change のみを期待する。現行 Glosa の「片方の CC だけを送る」挙動は E2/E1 ともテストで固定されているが、upstream の「MSB/LSB 両方を送る」出力はテストされていない。

### 14.3 Polyphonic Key Pressure (AFTER_K) の移調

upstream `EVENT_RCP` は `AFTER_K=0xED` と定義する。変換時には入力 key と pressure value を7-bit化し、通常ノートと同じ `keyShift`（PlayBias を含む）を加えたうえで、範囲外なら12半音単位で MIDI note number の範囲へ折り返す。upstream ソースコメントは、この octave-folding を公式プレイヤーの挙動として説明している。

Glosa の `Cmd.KeyPressure` (0xED) は `gt` を note number としてそのまま Polyphonic Key Pressure に出力し、track の `keyShift` / song の `PlayBias` を加えていない。したがって通常範囲内でも移調差が生じる。さらに範囲外入力の扱いも異なり、Glosa は `Seven(gt, vel)` が false ならイベントを出さない一方、upstream は `maskValues` で7-bit化してから移調・折り返しを行う。

ただし、upstream の「公式プレイヤーが折り返す」という記述は実装コメントであり、今回独立した公式仕様書や実機で確認した事実ではない。通常範囲内の keyShift 適用はコード上の差として確定できるが、範囲外折り返しの互換性判断は追加根拠を要する。

### 14.4 テスト設計案（未実装）

1. E2 と E1 をそれぞれ RCP2/G36 で生成し、同一 tick に CC#0、CC#32、Program Change がこの順で出るか、値が表のとおりかを検証する。
2. Key Pressure の key=60、PlayBias=2、track keyShift=-1（RCP raw keyShift 0x7F）を用い、出力 key=61 となるか確認する。これは通常範囲内の移調だけを検証する。
3. 境界ケースとして key=0 に keyShift=-1、key=127 に keyShift=+1 を与え、upstream の octave-folding 結果と Glosa の現状を別々に記録する。境界ケースは仕様・公式プレイヤー根拠を確認するまで修正要件とはしない。
4. 7-bit 範囲外の raw key / pressure を別ケースにし、upstream の mask と Glosa の reject の差を移調差と混同しない。
5. すべて RCP2/G36 両形式で行う。両形式は parser で共通 Event へ正規化されるため、同じ意味のイベントが Writer で同じ出力になることも確認対象とする。

### 14.5 現段階の結論

- **確認済み:** upstream E2 は CC#0=vel / CC#32=0 / Program=gt、E1 は CC#0=0 / CC#32=vel / Program=gt。
- **確認済み:** Glosa は E2/E1 とも該当する片方の Bank Select CC のみを出力する。
- **確認済み:** 既存テストは E2/E1 の片方 CC 出力をそれぞれ期待しており、現行挙動を固定している。
- **確認済み:** upstream の Polyphonic Key Pressure (ED) は keyShift/PlayBias を適用し、7-bit 化後に octave-folding する。
- **確認済み:** Glosa の Polyphonic Key Pressure (ED) は keyShift/PlayBias を適用せず、範囲外値は Seven() で出力対象外になる。
- **未確認:** octave-folding と7-bit mask が全公式 Recomposer player/version で一致するか。独立した仕様書・実機比較は未実施。
- **未実施:** 製品コード・テストコード変更、テスト実行、SMF 実ファイル比較。

参照: [upstream rcm_converter.js（確認したコミット）](https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_converter.js)


## 15. Yamaha D1/D2 の SysEx 生成経路と channel OFF 条件を追加照合（2026-12-17）

### 15.1 Glosa の現行テスト入力は旧定義に合わせている

AYamahaParameterGoesToAnXgModuleUntilTheTrackSaysOtherwise の入力列を再確認した。現行テストは次の順序でイベントを置いている。

| イベント | 現行テストでの値・意味 |
|---|---|
| D2 | 7E 00 を Yamaha parameter として送信（既定 device/base を使用） |
| D0 | 02 01 を base address として設定 |
| D1 | 11 4C を device/model として設定 |
| D2 | 00 05 を checksum 付き parameter として送信 |
| D3 | 40 7F を checksum なし XG parameter として送信 |

これは Glosa の現行 Cmd 定義（D1=device、D2=parameter）には整合するが、upstream の RCP イベント表とは逆である。upstream 定義に合わせる場合、テスト入力の意味を次のように組み替える必要がある。

| 順序 | イベント | 値 | upstream の意味 |
|---:|---|---|---|
| 1 | D0 | 02 01 | Yamaha base address |
| 2 | D2 | 11 4C | Yamaha device/model |
| 3 | D1 | 00 05 | checksum 付き Yamaha parameter |
| 4 | D3 | 40 7F | checksum なし XG parameter |

### 15.2 SysEx の組み立て・checksum は Glosa に既存実装がある

Glosa の Cmd.YamahaParameter は Exclusive ヘルパーを使い、テンプレート内の 0x83 で checksum の加算を開始し、0x84 で (0x80 - sum) & 0x7F を出力する。テンプレートは Yamaha manufacturer ID 43、device/model、base address、parameter address/value、checksum の順で構成されている。

今回の入力値では checksum 対象は 02 01 00 05 であり、7-bit 合計は 8、checksum は 0x78 となる。従って upstream の役割定義に合わせた場合の期待 SysEx は次のとおり。

- D1: F0 43 11 4C 02 01 00 05 78 F7
- D3: F0 43 11 4C 02 01 40 7F F7

**確認済み:** Glosa には checksum を含む Yamaha parameter SysEx の生成機構が既にある。D1/D2 のイベント役割を upstream に合わせても、少なくともこの例の checksum 算出方式そのものを新規実装する必要はない。主な変更候補はイベント ID の対応である。

### 15.3 Yamaha 系イベントの channel OFF 条件にも実装差がある

upstream の EVENT_RCP 変換処理をイベントごとに検索し、次の各ケースが chNo >= 0 の条件内に置かれていることを確認した。

- YamBase (D0): Yamaha base address の状態更新
- YamPara (D1): 既定値の初期化を含む Yamaha parameter SysEx の生成
- YamDev (D2): Yamaha device/model の状態更新
- XGPara (D3): XG parameter SysEx の生成

一方、Glosa の Writer では Cmd.YamahaBase、Cmd.YamahaDevice、Cmd.YamahaParameter、Cmd.XgParameter の各 case に、同等の channel >= 0 判定が見当たらない。YamahaParameter の Exclusive テンプレートにも [ch] 置換子は含まれないため、channel OFF でも SysEx を生成し得る。D0/D2 の状態更新も channel OFF で行われ得る。

この差は、第2.7節で扱った「Channel OFF トラックの SysEx」全般の判断と関連するが、Yamaha 系イベントに限れば upstream の抑止条件を個別に確認できた。upstream 互換性を採る場合、D1/D2 の ID 修正と channel OFF 条件の採否は別々にテストすべきである。

### 15.4 D1/D2 の修正候補と期待値を分離する

同じ fixture で次の2点を同時に変更すると、失敗時に原因を区別できない。

1. D1/D2 のイベント ID 解釈を入れ替える。
2. channel OFF 時の Yamaha state/SysEx 処理を upstream に合わせる。

従ってテストは少なくとも次のように分ける。

- **ID・byte 列テスト:** channel 有効のトラックで D0/D2/D1/D3 を順に置き、上記 D1/D3 の SysEx 全 byte を検証する。RCP2 と G36 の双方で実施する。
- **channel OFF テスト:** channel OFF のトラックで D0/D2 の状態更新と D1/D3 の SysEx が発生するかを、Glosa 現状と upstream の挙動差として独立に検証する。
- **既定値テスト:** D0/D2 を明示しない D1/D3 の場合に、Glosa の fallback（device/model 10 4C、base 00 00）が upstream の default settings と一致することを確認する。

### 15.5 現段階の結論

- **確認済み:** Glosa の既存 Yamaha テストは D1=device、D2=parameter という現行定義に沿った入力列であり、upstream の D1=parameter、D2=device とは逆。
- **確認済み:** Glosa の Yamaha parameter checksum helper は今回の値に対して 0x78 を生成する構造であり、期待 byte 列と整合する。
- **確認済み:** upstream は D0/D1/D2/D3 の全てで chNo >= 0 を要求する。Glosa の対応 case には同じ条件が見当たらない。
- **確認済み:** upstream と Glosa の Yamaha default device/model (10 4C) および base address (00 00) は一致する。
- **未確認:** RCP2/G36 fixture を実際に両 converter へ通した byte-level の比較、および実機・公式プレイヤーでの動作確認。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- [upstream rcm_converter.js（固定コミット）](https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_converter.js)
- [upstream index.html のイベント表示定義（固定コミット）](https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/index.html)
- Glosa RcpConverter.cs と RcpConverterTests.cs（本調査ブランチ）


## 16. RCP2/G36 共通テストベクトルの構築条件と channel OFF 差の切り分け（2026-12-17）

### 16.1 RcpBuilder は両形式で同じ論理イベントを生成できる

tests/Glosa.Tests/RcpBuilder.cs を確認した。

- new RcpBuilder(g36: false) は RCP2。イベントは4 byte [command, ST, GT, velocity]。
- new RcpBuilder(g36: true) は G36。イベントは6 byte [command, velocity, ST-low, ST-high, GT-low, GT-high]。
- RcpTrack.Command(cmd, st, gt, vel) は共通 API で、形式ごとの byte 配置は BuildRcp() / BuildG36() が行う。
- RCP2 track header は44 byte、G36 track header は46 byte。どちらも MIDI channel は符号付き byte として格納される。
- Track(-1, ...) は header に 0xFF を書き、Glosa parser は (sbyte) として読み戻すため MidiCh == -1 になる。

Glosa の ReadRcp3() は G36 の各イベントを new Event(command, ST16, GT16, velocity, ...) に正規化している。upstream の convertEvent6byte() も通常イベントについて [command, ST16, GT16, velocity] に変換する。従って D0/D1/D2/D3 の通常イベントでは、RCP2/G36 の両形式に同一の RcpTrack.Command(...) 呼び出しを使える。

### 16.2 ID・byte列テストの具体的な fixture

upstream の意味に合わせた論理イベント列は次の4つ。各イベントは ST=0 とする。

| 呼び出し | RCP2 の生 byte | G36 の生 byte | upstream の意味 |
|---|---|---|---|
| Command(0xD0, 0, 0x02, 0x01) | D0 00 02 01 | D0 01 00 00 02 00 | Base = 02 01 |
| Command(0xD2, 0, 0x11, 0x4C) | D2 00 11 4C | D2 4C 00 00 11 00 | Device/Model = 11 4C |
| Command(0xD1, 0, 0x00, 0x05) | D1 00 00 05 | D1 05 00 00 00 00 | Parameter = 00 05 |
| Command(0xD3, 0, 0x40, 0x7F) | D3 00 40 7F | D3 7F 00 00 40 00 | XG Parameter = 40 7F |

これらを Track(0, ...) 内に順に配置すれば、両形式とも parser 内部では同じ4イベント値になる。期待 SysEx は第15.2節の2 byte 列（D1 parameter と D3 XG parameter）である。

**重要:** 現行 Glosa は D1/D2 の役割が逆なので、この upstream 意味の fixture は現行実装では期待どおりにならない。これは fixture の誤りではなく、既知の ID mapping 差を露呈させるテストである。

### 16.3 channel OFF テストは D3 と D0 を使うと ID 差を避けられる

D1/D2 の役割が未修正の状態で channel gating だけを調べると、ID mapping 差が交絡する。そこで、両実装で意味が一致している D0（Yamaha Base）と D3（XG Parameter）を使う。

**ケース A: channel OFF のまま D3**

- fixture: Track(-1, t => t.Command(0xD3, 0, 0x40, 0x7F).End())
- Glosa: D3 の case は Seven(gt, vel) のみで判定し、smf.SysEx(...) を呼ぶ。channel OFF でも SysEx が出る。
- upstream: EVENT.XGPara case 全体が if (chNo >= 0) の内側にあるため、SysEx は出ない。

**ケース B: channel OFF 中に D0 を設定し、その後 channel を有効化して D3**

- fixture: Track(-1, t => t.Command(0xD0, 0, 0x02, 0x01).Command(0xE6, 0, 1, 0).Command(0xD3, 0, 0x40, 0x7F).End())
- E6 の GT=1 は MIDI channel 1（header表記では0）を意味し、Glosa/upstream とも channel = 0 になる。
- Glosa: D0 は channel 条件なしで yamahaBase を更新するため、後続 D3 は base 02 01 を使用する。
- upstream: channel OFF 中の D0 は無視されるため、後続 D3 は default base 00 00 を使用する。
- このケースでは D1/D2 を使わないため、既知の ID mapping 差と独立して base state の gating を確認できる。

D2（Device/Model）の channel OFF 中の state 更新は、Glosa の現行 D1/D2 逆転が解消された後に、同様の手順で別テストにする。現時点で D2 を upstream の意味として入力すると、Glosa は Parameter として扱うため、状態 gating の単独試験にならない。

### 16.4 channel OFF 時の Yamaha Parameter は helper の呼び出し方も異なる

Glosa の Cmd.YamahaParameter は Exclusive(..., 0, gt, vel) と、channel 引数に定数 0 を渡している。テンプレートにも 0x82（channel 挿入・channel 未設定なら中止）を含まない。従って Exclusive 内部の channel 未設定判定を通らず、track channel が -1 でも SysEx を生成する。

対して upstream の YamPara case は if (chNo >= 0) の内側で SysEx を作る。これは単なる helper 実装の違いではなく、イベント case の適用条件の違いである。

### 16.5 テスト計画の整理

| テスト | 形式 | 目的 | ID差との交絡 |
|---|---|---|---|
| D0/D2/D1/D3 の通常 byte列 | RCP2 + G36 | event normalization と SysEx bytes | ID差そのものを検出 |
| channel OFF の D3 | RCP2 + G36 | SysEx 出力 gating | なし |
| channel OFF D0 → E6 enable → D3 | RCP2 + G36 | Base state update gating | なし |
| channel OFF D2 → E6 enable → D1/D3 | RCP2 + G36 | Device state update gating | 現行 D1/D2 差と交絡。ID修正後に実施 |
| channel OFF の D1 | RCP2 + G36 | Yamaha Parameter gating | 現行 D1/D2 差と交絡。ID修正後に実施 |

### 16.6 現段階の結論

- **確認済み:** RcpBuilder は同じ Command(cmd, st, gt, vel) API で RCP2/G36 のイベントを適切な異なる byte layout に書き分ける。
- **確認済み:** Glosa と upstream の G36 parser/converter は通常イベントの6-byte配置を同じ論理順序に正規化する。
- **確認済み:** channel OFF の D3 は Glosa で SysEx が生成され、upstream では抑止される。
- **確認済み:** channel OFF 中の D0 は Glosa の base state を更新するが、upstream は channel OFF のため更新しない。E6 で channel を有効化した後の D3 出力で差を観測できる。
- **確認済み:** Glosa Yamaha Parameter の Exclusive helper 呼び出しは channel 引数 0 固定であり、track channel を検査しない。
- **未確認:** 上記 fixture を実際に converter に通した実行結果。今回はコード読解のみであり、テストは実行していない。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- Glosa RcpBuilder.cs（本調査ブランチ）
- Glosa RcpConverter.cs（本調査ブランチ）
- Glosa RcpConverterTests.cs（本調査ブランチ）
- [upstream rcm_converter.js（固定コミット）](https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_converter.js)


## 17. Yamaha D1/D2 既存テストと upstream 意味の fixture を byte-level で静的比較（2026-12-17）

### 17.1 既存 Glosa テストが実際に検証している出力

`AYamahaParameterGoesToAnXgModuleUntilTheTrackSaysOtherwise` のテスト本体を再確認した。入力列は D2(7E 00) → D0(02 01) → D1(11 4C) → D2(00 05) → D3(40 7F) であり、テストは SysEx を次の3件と完全一致で比較する。

| 順 | 出力 byte 列 | 由来 |
|---:|---|---|
| 1 | `F0 43 10 4C 00 00 7E 00 02 F7` | 最初の D2。既定 device/model と base を使用した Yamaha parameter。checksum=02 |
| 2 | `F0 43 11 4C 02 01 00 05 78 F7` | D0/D1 で更新後の D2。checksum=78 |
| 3 | `F0 43 11 4C 02 01 40 7F F7` | D3。checksum なし XG parameter |

これは現行 Glosa の割り当て D1=device/model、D2=parameter と整合する。特に2件目は `02 + 01 + 00 + 05 = 08` なので checksum は `(0x80 - 0x08) & 0x7F = 0x78`。1件目は `0x7E` の補数で `0x02` となる。テストソースにはこの3 byte 列が明示されている（ただし今回テストは実行していない）。

### 17.2 upstream 意味のイベント列を現行 Glosa に入力した場合の静的導出

第16.2節の upstream 意味の fixture を再掲する。

1. D0 = `02 01`（Base）
2. D2 = `11 4C`（Device/Model）
3. D1 = `00 05`（Yamaha Parameter）
4. D3 = `40 7F`（XG Parameter）

現行 Glosa の `Cmd` 定義は D1=device、D2=parameter のままである。Writer の case と Exclusive helper を順に追うと、出力は次のようになる。

| 入力イベント | 現行 Glosa での解釈 | 状態・出力 |
|---|---|---|
| D0 `02 01` | YamahaBase | base state を `02 01` に更新 |
| D2 `11 4C` | YamahaParameter | **SysEx を1件出力**。device/model は未設定なので既定 `10 4C`、base は `02 01`、parameter は `11 4C` |
| D1 `00 05` | YamahaDevice | device/model state を `00 05` に更新。SysEx は出さない |
| D3 `40 7F` | XgParameter | SysEx を1件出力。device/model `00 05`、base `02 01` |

従って、現行 Glosa の出力 byte 列は静的導出上、次の2件となる。

- D2 として誤解釈された parameter 出力: `F0 43 10 4C 02 01 11 4C 20 F7`
  - checksum 対象の合計は `02 + 01 + 11 + 4C = 60h`。checksum は `(0x80 - 0x60) & 0x7F = 0x20`。
- D3 出力: `F0 43 00 05 02 01 40 7F F7`

一方、upstream の同じ論理イベント列では D2 は device/model state 更新、D1 が Yamaha parameter SysEx となるため、期待出力は次の2件である。

- D1: `F0 43 11 4C 02 01 00 05 78 F7`
- D3: `F0 43 11 4C 02 01 40 7F F7`

差分は明確である。現行 Glosa では本来 state 更新だけである D2 の位置に余分な SysEx が発生し、D1 の位置では parameter SysEx が発生せず、後続 D3 の device/model も `11 4C` ではなく `00 05` になる。

### 17.3 根拠となる実装経路

- Glosa `RcpConverter.cs` の Cmd 定義は `YamahaDevice = 0xD1`、`YamahaParameter = 0xD2`。
- Glosa Writer は D1 で `yamahaDevice` state を更新し、D2 で既定値 `(0x10, 0x4C)` と `yamahaBase` を参照して Exclusive を生成する。
- Glosa `Exclusive` は template の `0x83` で checksum 合計を初期化し、`0x84` で `(0x80 - sum) & 0x7F` を出力する。D2 case は channel 引数に定数 0 を渡すため、この template には track channel の未設定チェックもない。
- upstream の固定コミットでは `EVENT_RCP` の D1 が YamPara、D2 が YamDev。YamDev は state 更新のみ、YamPara は `[0x43, ...yamDev, 0x83, ...yamBase, 0x80, 0x81, 0x84]` を作って SysEx 化する。
- upstream の YamBase/YamDev/YamPara/XGPara はいずれも `chNo >= 0` の内側で処理される。既定値は device/model `10 4C)、base `00 00`。

### 17.4 現段階の結論と確度

- **確認済み（ソース・テスト記述）:** 既存 Glosa テストは旧割り当て D1=device、D2=parameter に基づき、SysEx 3件の byte 列を期待値として記述している。
- **確認済み（実装読解）:** upstream 意味の D0/D2/D1/D3 fixture を現行 Glosa に与えると、D2 の位置で誤った Yamaha parameter SysEx が出て、D1 は device state 更新として処理される。
- **静的導出:** 上記 fixture に対する現行 Glosa の出力は `F0 43 10 4C 02 01 11 4C 20 F7` と `F0 43 00 05 02 01 40 7F F7` の2件と予測される。これはコード経路・checksum 算式から導いた値であり、converter 実行で観測した結果ではない。
- **確認済み:** upstream の期待出力は D1 parameter SysEx `F0 43 11 4C 02 01 00 05 78 F7` と D3 SysEx `F0 43 11 4C 02 01 40 7F F7`。
- **未確認:** この fixture を実際に RCP2/G36 の両 converter に通した出力、実ファイル・実機・公式 player との比較。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- Glosa `src/Glosa.Core/Rcp/RcpConverter.cs`（本調査ブランチ）
- Glosa `tests/Glosa.Tests/RcpConverterTests.cs` の `AYamahaParameterGoesToAnXgModuleUntilTheTrackSaysOtherwise`
- [upstream rcm_converter.js（固定コミット）](https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_converter.js)


## 18. E6（MIDI Channel）による channel OFF 復帰と Yamaha イベントの分離（2026-12-17）

### 18.1 E6 の値変換は Glosa/upstream で一致

Glosa Writer の `Cmd.MidiChannel` case:
- GT が 0〜32 の場合に処理する。
- `midiCh = gt - 1` とする。
- `channel = midiCh >= 0 ? midiCh % 16 : -1`。
- `midiCh >= 0` の場合は `port = midiCh / 16`。GT=0 の場合は既存 port を維持する。

upstream の `EVENT_RCP.MIDI_CH` case も同じ変換:
- GT 0〜32 を受け付ける。
- `midiCh = gt - 1`。
- `chNo = midiCh >= 0 ? midiCh % 16 : -1`。
- `midiCh >= 0` の場合に `portNo = Math.trunc(midiCh / 16)`。GT=0 では portNo を維持する。

従って次の対応は両者で一致する。

| E6 GT | 内部 MIDI channel | channel state | port |
|---:|---:|---|---:|
| 0 | -1 | OFF | 直前の port を維持 |
| 1 | 0 | channel 1 | 0 |
| 16 | 15 | channel 16 | 0 |
| 17 | 16 | channel 1 | 1 |
| 18 | 17 | channel 2 | 1 |
| 32 | 31 | channel 16 | 1 |

Glosa 既存テスト `AChannelChangeToNoneSilencesTheTrackUntilItIsGivenOneAgain` は E6 GT=0 で OFF にし、E6 GT=1 で復帰する流れを検証している。`AChannelChangePast16MovesTheTrackToTheNextPort` は GT=18 で port B/channel 2 に移ることを検証している。今回の調査ではテストを実行していない。

### 18.2 Yamaha イベントの channel OFF gating は E6 とは別の差分

upstream 固定コミットでは、RCP/G36 の Yamaha 関連4イベントがすべて `if (chNo >= 0)` の内側にある。

- D0 / YamBase: Base address state 更新を抑止
- D2 / YamDev: Device/Model state 更新を抑止
- D1 / YamPara: Yamaha parameter SysEx 出力を抑止
- D3 / XGPara: XG parameter SysEx 出力を抑止

対して現行 Glosa Writer では、D0/D1 の state 更新、D2 の Yamaha parameter SysEx、D3 の XG SysEx のいずれにも `channel >= 0` 相当の条件がない。D2 の Exclusive 呼び出しは channel 引数に定数 0 を渡し、template に channel placeholder `0x82` も含まれないため、track channel OFF でも出力可能である。D3 は直接 `smf.SysEx` を呼び、同様に channel OFF を判定しない。

従って、E6 変換が一致していても、OFF 中の Yamaha イベントを処理する条件は一致していない。

### 18.3 E6 復帰を使った状態保持の分離テスト案

以下はコード変更ではなく、将来のテスト設計案。いずれも RCP2 と G36 の両方で同じ論理イベント列を構成できる。

**A. OFF 中の D0 state 更新が無視されるか**

1. Track header channel = OFF（-1）
2. D0 = `02 01`
3. E6 GT=1（channel 1 に復帰）
4. D3 = `40 7F`

期待:
- upstream: OFF 中の D0 は無視されるため、D3 は default base `00 00` を使用。
- 現行 Glosa: D0 が OFF 中でも state を更新するため、D3 は base `02 01` を使用。

**B. OFF 中の D3 が出力されないか**

1. Track header channel = OFF（-1）
2. D3 = `40 7F`
3. E6 GT=1（channel 1 に復帰）
4. D3 = `40 7F`

期待:
- upstream: 最初の D3 は出力せず、復帰後の D3 のみ出力。
- 現行 Glosa: 両方の D3 を出力する。

**C. OFF 中の D2（Device/Model）state 更新が無視されるか**

D1/D2 の意味を upstream に合わせた後に実施する。現状は Glosa D2 が parameter と解釈されるため、D2 の state 更新だけを独立して比較できない。

1. Track header channel = OFF
2. D2 = `11 4C`（upstream Device/Model）
3. E6 GT=1
4. D3 = `40 7F`

期待:
- upstream: OFF 中の D2 を無視し、D3 は default device/model `10 4C`。
- D1/D2 mapping と gating を修正した Glosa: 同じく default `10 4C`。
- mapping だけを直して gating を直さない場合: D3 は `11 4C` を使うため差が残る。

**D. OFF 中の D1（Yamaha Parameter）SysEx 抑止**

D1/D2 の意味を upstream に合わせた後に実施する。

1. Track header channel = OFF
2. D0 = `02 01`、D2 = `11 4C`（どちらも OFF 中なので upstream は無視）
3. D1 = `00 05`（OFF 中なので SysEx を出さない）
4. E6 GT=1
5. D1 = `00 05`（復帰後なので default device/base を使って出力）

このケースでは「OFF 中の状態更新抑止」と「OFF 中の SysEx 抑止」を同じ fixture に混ぜると原因の切り分けが難しくなるため、A〜C と別テストにするのが望ましい。

### 18.4 結論・確度・未解決事項

- **確認済み（両ソース）:** E6 GT の 0〜32 の変換、channel OFF の表現、channel 1〜16 と port A/B の算出は一致する。
- **確認済み（既存テスト記述）:** Glosa は E6 GT=0 で OFF、GT=1 で channel 1 に復帰するテストを持つ。port B/channel 2 への変更テストも存在する。
- **確認済み（ソース）:** upstream は D0/D1/D2/D3 を channel active 時だけ処理する。現行 Glosa は該当 Yamaha case で同じ gating を行っていない。
- **未確認:** E6 の後に出る MIDI Port meta event の細部を含む RCP2/G36 実出力比較。
- **未確認:** 上記 A〜D の fixture を実際に両 converter で実行した出力。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- Glosa `src/Glosa.Core/Rcp/RcpConverter.cs` の `Cmd.MidiChannel` case と Yamaha cases
- Glosa `tests/Glosa.Tests/RcpConverterTests.cs` の channel change tests
- [upstream rcm_converter.js（固定コミット）](https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_converter.js)


## 19. Yamaha channel OFF A〜D の RCP2/G36 byte-level テストベクター（2026-12-17）

### 19.1 byte layout と前提

本節は第18.3節の A〜D を、RcpBuilder の論理呼び出しとイベント byte 列に展開したテスト設計メモである。**完全な RCP2/G36 ファイル全体の hex dump ではなく、track header の channel OFF 設定と event payload を分けて記載する。** header のサイズ・track size・イベント byte layout は第16節の確認結果に従う。

- 共通 header 条件: track header の MIDI channel は OFF。Glosa parser が読む値は `MidiCh == -1`（header の channel byte は `FF`）。
- 各イベントの Step Time は 0。
- RCP2 event: `[command, ST, GT, velocity]`（4 bytes）。
- G36 event: `[command, velocity, ST-low, ST-high, GT-low, GT-high]`（6 bytes）。
- E6 GT=1 は channel 1（内部 channel index 0）、port A。
- 以下の SysEx は MIDI track に出る F0〜F7 の byte 列。MIDI Port meta event 等の付随イベントは比較対象から除外する。

### 19.2 A〜D 共通 event byte 対応表

| 論理イベント | RCP2 payload | G36 payload |
|---|---|---|
| D0 GT=02, velocity=01（Base 02 01） | `D0 00 02 01` | `D0 01 00 00 02 00` |
| D2 GT=11, velocity=4C（Device/Model 11 4C） | `D2 00 11 4C` | `D2 4C 00 00 11 00` |
| D1 GT=00, velocity=05（Parameter 00 05） | `D1 00 00 05` | `D1 05 00 00 00 00` |
| D3 GT=40, velocity=7F（XG Parameter 40 7F） | `D3 00 40 7F` | `D3 7F 00 00 40 00` |
| E6 GT=01（channel 1 に復帰） | `E6 00 01 00` | `E6 00 00 00 01 00` |

### 19.3 ケース A — OFF 中の D0 state 更新

論理イベント列（track header channel OFF）:

`D0(02,01) → E6(01) → D3(40,7F) → TrackEnd`

- RCP2 payload: `D0 00 02 01 E6 00 01 00 D3 00 40 7F`
- G36 payload: `D0 01 00 00 02 00 E6 00 00 00 01 00 D3 7F 00 00 40 00`

期待 SysEx:

| 実装 | 出力 |
|---|---|
| upstream | `F0 43 10 4C 00 00 40 7F F7` |
| 現行 Glosa（静的予測） | `F0 43 10 4C 02 01 40 7F F7` |

理由: upstream は OFF 中の D0 を無視し、既定 Base `00 00` のまま。Glosa は OFF 中も D0 state を `02 01` に更新する。D1/D2 ID 差を使わず Base state gating のみを検査できる。

### 19.4 ケース B — OFF 中の D3 SysEx 出力抑止

論理イベント列:

`D3(40,7F) → E6(01) → D3(40,7F) → TrackEnd`

- RCP2 payload: `D3 00 40 7F E6 00 01 00 D3 00 40 7F`
- G36 payload: `D3 7F 00 00 40 00 E6 00 00 00 01 00 D3 7F 00 00 40 00`

期待 SysEx:

| 実装 | 出力 |
|---|---|
| upstream | 1件: `F0 43 10 4C 00 00 40 7F F7` |
| 現行 Glosa（静的予測） | 2件: `F0 43 10 4C 00 00 40 7F F7` が2回 |

理由: upstream は OFF 中の最初の D3 を処理せず、E6 復帰後の D3 のみ出力。Glosa は channel OFF を判定せず両方を出力する。状態更新を含まないため、D3 output gating の単独試験になる。

### 19.5 ケース C — OFF 中の D2 Device/Model state 更新抑止

このケースは D1/D2 mapping 差と channel gating 差を分離するため、**mapping を upstream に合わせた後の検証用**とする。

論理イベント列:

`D2(11,4C) → E6(01) → D3(40,7F) → TrackEnd`

- RCP2 payload: `D2 00 11 4C E6 00 01 00 D3 00 40 7F`
- G36 payload: `D2 4C 00 00 11 00 E6 00 00 00 01 00 D3 7F 00 00 40 00`

期待 SysEx:

| 実装状態 | 出力 |
|---|---|
| upstream | 1件: `F0 43 10 4C 00 00 40 7F F7` |
| Glosa の mapping と gating の両方を upstream 同等にした場合 | 同じく1件 |
| Glosa の mapping のみ修正し、gating を未修正の場合 | 1件: `F0 43 11 4C 00 00 40 7F F7` |
| 現行 Glosa（旧 mapping のまま、静的予測） | D2 の位置で余分な Yamaha parameter SysEx `F0 43 10 4C 00 00 11 4C 23 F7` を出し、その後 D3 は既定 device/model `10 4C` で出力 |

理由: upstream は OFF 中の D2 state 更新を無視するため、復帰後の D3 は既定 device/model `10 4C` を使用。mapping だけを直した Glosa は OFF 中も `11 4C` に更新するため、gating の未修正が D3 の header に現れる。現行 Glosa の挙動は D2 が parameter と誤解釈されるので、state gating の単独比較には使えない。

### 19.6 ケース D — OFF 中の D1 Yamaha Parameter SysEx 抑止

これも D1/D2 mapping を upstream に合わせた後の検証用。OFF 中の state 更新（D0/D2）と D1 出力抑止を同じ列に含むため、実際のテスト実装では必要に応じて state gating と output gating を別々のテストに分割する。

論理イベント列:

`D0(02,01) → D2(11,4C) → D1(00,05) → E6(01) → D1(00,05) → TrackEnd`

- RCP2 payload: `D0 00 02 01 D2 00 11 4C D1 00 00 05 E6 00 01 00 D1 00 00 05`
- G36 payload: `D0 01 00 00 02 00 D2 4C 00 00 11 00 D1 05 00 00 00 00 E6 00 00 00 01 00 D1 05 00 00 00 00`

期待 SysEx（mapping と channel gating が upstream 同等の場合）:

- OFF 中の D0/D2/D1 はすべて無視され、SysEx は出ない。
- E6 復帰後の D1 のみ1件出力: `F0 43 10 4C 00 00 00 05 7B F7`
- checksum: `(0x80 - (0x00 + 0x00 + 0x00 + 0x05)) & 0x7F = 0x7B`

比較上の注意: mapping のみ修正し gating を未修正の場合、OFF 中の D0/D2 state が残り、OFF 中の D1 も出力される。現行 Glosa は D1/D2 が逆なので、この fixture の現行出力は Yamaha parameter 出力の位置自体が異なる。したがって現行実装の差分確認には、まず A/B を使い、mapping 修正後に C/D を使う。

### 19.7 確度・未確認事項

- **確認済み（ソース読解と第16節の layout 確認）:** 上表の RCP2 4-byte / G36 6-byte event payload は同一の論理イベント値を表す。E6 GT=1 の値も両形式で同じ意味になる。
- **静的導出:** A〜D の SysEx byte 列と出力件数は、Glosa/upstream のイベント case、state 初期値、checksum 処理から導いた予測である。実 converter の出力を観測した値ではない。
- **確認済み（upstream source）:** Yamaha D0/D1/D2/D3 の処理は channel active 条件の内側にある。
- **確認済み（Glosa source）:** 現行 Glosa の該当 case に同等の channel OFF guard はなく、D1/D2 の ID mapping も upstream と逆。
- **未確認:** RCP2/G36 の完全なファイルを生成し、両 converter に通した実出力。今回記載したものは track event payload であり、ファイル全体の header/track size を含む dump ではない。
- **未確認:** MIDI Port meta event や End-of-Track tick を含む SMF 全体の byte-level 差分。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- Glosa `RcpBuilder`（第16節で確認した builder layout）
- Glosa `src/Glosa.Core/Rcp/RcpConverter.cs` の Yamaha cases
- [upstream rcm_converter.js（固定コミット）](https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_converter.js)


## 20. A/B fixture の完全な RCP2/G36 track layout と SMF chunk 静的導出（2026-12-17）

### 20.1 RcpBuilder が生成するファイル全体の構造

第19節の event payload を、実際の `RcpBuilder.BuildRcp()` / `BuildG36()` の書き込み処理に当てはめた。以下はヘッダー全体のゼロ埋め byte dump ではなく、固定ヘッダー長、track header のフィールド位置、track size、event body を含むファイル構造の確定値である。

| 項目 | RCP2 | G36 |
|---|---:|---:|
| 固定 file header 長 | `0x586` = 1414 bytes | `0xC98` = 3224 bytes |
| track header 長 | 44 bytes | 46 bytes |
| track size field | track header 先頭、UInt16 LE | track header 先頭、UInt32 LE |
| track size の意味 | header + event body | header + event body |
| channel byte | track header +4 | track header +6 |
| track number byte | track header +2 | track header +4 |
| event 長 | 4 bytes | 6 bytes |

RCP2 の channel OFF は track header byte offset `+4 = FF`。G36 は `+6 = FF`。どちらも parser が signed byte として読むと `-1` になる。G36 固定ヘッダーには track count が offset `0x208`（UInt16 LE）、TimeBase が `0x20A`、Tempo が `0x20C` に置かれる。RCP2 builder は固定ヘッダー後に track header/body を順次追加する。

### 20.2 A/B fixture のファイル長と track size

A・B とも、イベントは3つの通常イベント＋TrackEnd FE の合計4件。Step Time はすべて0。

| ケース | 形式 | event body 長 | track size (header込み) | file 全体の長さ |
|---|---|---:|---:|---:|
| A | RCP2 | 16 bytes | 60 = `0x003C` | 1474 = `0x5C2` |
| A | G36 | 24 bytes | 70 = `0x00000046` | 3294 = `0xCDE` |
| B | RCP2 | 16 bytes | 60 = `0x003C` | 1474 = `0x5C2` |
| B | G36 | 24 bytes | 70 = `0x00000046` | 3294 = `0xCDE` |

従って track size field の byte 値は RCP2 が `3C 00`、G36 が `46 00 00 00`。track header に続く event body は次のとおり。

**ケース A: D0 → E6 → D3 → FE**

- RCP2:
  `D0 00 02 01 E6 00 01 00 D3 00 40 7F FE 00 00 00`
- G36:
  `D0 01 00 00 02 00 E6 00 00 00 01 00 D3 7F 00 00 40 00 FE 00 00 00 00 00`

**ケース B: D3 → E6 → D3 → FE**

- RCP2:
  `D3 00 40 7F E6 00 01 00 D3 00 40 7F FE 00 00 00`
- G36:
  `D3 7F 00 00 40 00 E6 00 00 00 01 00 D3 7F 00 00 40 00 FE 00 00 00 00 00`

FE は RCP/G36 側の track end command であり、SMF の `FF 2F 00` と同じ byte ではない。

### 20.3 A/B で MIDI Port meta event が発生しない理由

Writer は track header の MIDI channel から初期 port を算出する。channel OFF（`midiCh=-1`）では初期 port は0。E6 GT=1 の処理では channel が0になり、GT=1 の port も0。port 変更条件 `port != oldPort` は成立しない。

そのため A/B とも E6 による channel 復帰で MIDI Port meta event（`FF 21 01 00`）は生成されない。これは channel OFF の解除と port 変更が別の状態であることを示す。port A 内の channel 1 に戻るだけなら Port meta は不要。

### 20.4 Glosa が生成する SMF の track 構造

Glosa Writer の Build 経路を確認した結果:

- SMF は format 1。
- track 0 は conductor track。track name（空文字）、tempo、End-of-Track を持つ。
- track 1 は RCP の各入力 track に対応する。今回の fixture は1入力 trackなので SMF は合計2 tracks。
- 通常 track の先頭には track name meta event（`FF 03`）を追加する。今回の track memo は空なので payload length は0。
- SysEx は `F0` + VLQ(`message.Length - 1`) + message の F0 を除いた残り byte 列として書かれる。
- 通常 track の `SmfTrack.Encode()` は登録済みイベントを delta time 付きで並べるだけで、End-of-Track meta event を追加しない。
- conductor track には `FF 2F 00` が明示的に追加される。

今回の初期条件では全イベントが tick 0。よって delta time はすべて `00`。track name meta は `00 FF 03 00`。D3 SysEx は `00 F0 08 43 10 4C 00 00 40 7F F7` となる（F0〜F7 の元メッセージは9 bytes、SMF の F0 event length は F0 を除く8 bytes）。

### 20.5 A/B の SMF event-track byte 列（Glosa のソースからの静的導出）

**ケース A**

upstream と Glosa のどちらも D0 の適用後に D3 を出力する。ただし upstream は OFF 中の D0 を無視し、Glosa は D0 を保持する。今回の D3 は device/model と base を使うが、D0 は base だけを変えるため、両者の SysEx は次のように異なる。

- upstream expected event: `F0 43 10 4C 00 00 40 7F F7`
- 現行 Glosa expected event: `F0 43 10 4C 02 01 40 7F F7`

Glosa event-track body（track name + SysEx）:
`00 FF 03 00 00 F0 08 43 10 4C 02 01 40 7F F7`

body length は15 bytes（`0x0F`）。upstream の SysEx payload に置き換えた場合も、track name を含む event-track body length は15 bytes。

**ケース B**

- upstream: OFF 中の最初の D3 を抑止し、E6 復帰後の D3 だけを出力。
- 現行 Glosa: OFF 中も最初の D3 を出力し、復帰後の D3 も出力。

upstream expected event-track body:
`00 FF 03 00 00 F0 08 43 10 4C 00 00 40 7F F7`

現行 Glosa event-track body:
`00 FF 03 00 00 F0 08 43 10 4C 00 00 40 7F F7 00 F0 08 43 10 4C 00 00 40 7F F7`

- upstream body length: 15 bytes（`0x0F`）
- Glosa body length: 26 bytes（`0x1A`）

### 20.6 SMF header / conductor track の共通部分

RcpBuilder の既定 TimeBase=48、Tempo=120、Title/Memo は空。Glosa の SMF header は次の値になる。

- `MThd` length 6
- format 1
- track count 2（conductor + 1 event track）
- division 48（`00 30`）

header byte 列:
`4D 54 68 64 00 00 00 06 00 01 00 02 00 30`

conductor track body:
`00 FF 03 00 00 FF 51 03 07 A1 20 00 FF 2F 00`

- track name: 空（4 bytes）
- tempo 120 BPM: `07 A1 20` microseconds per quarter note（7 bytes total）
- End-of-Track: tick 0（4 bytes）
- conductor body length: 15 bytes（`0x0F`）

従って Glosa の SMF 全体長は次のとおり。

| ケース | event track body | SMF 全体長 |
|---|---:|---:|
| A | 15 bytes | 60 bytes |
| B upstream 相当 | 15 bytes | 60 bytes |
| B 現行 Glosa | 26 bytes | 71 bytes |

注: upstream の event-track body 全体については、今回は channel OFF の SysEx 件数・byte 列と upstream の SMF chunk writer を確認した。upstream 側の track-name meta の設定内容まで本節の byte 列として断定せず、上記の event-track body は Glosa の完全な静的導出、upstream 欄は track-name を除いた SysEx 出力比較を主眼とする。

### 20.7 結論・確度・未確認事項

- **確認済み（RcpBuilder source）:** RCP2/G36 の固定 header 長、track header 長、channel byte offset、track size の幅と endian、track size が header を含むこと。
- **確認済み（RcpBuilder sourceからの算術導出）:** A/B の track size と file 全体長。実際に Build() を実行して取得した dump ではない。
- **確認済み（Glosa Writer source）:** track name meta、port meta の生成条件、SysEx の SMF encoding、conductor EOT、通常 track の EOT 非追加。
- **確認済み（upstream source）:** SMF chunk writer は track event を delta time 付きで chunk 化し、SysEx は F0 event として出力する。今回の upstream event gating は channel OFF 条件で判定できる。
- **静的導出:** A/B の SMF event-track body と全体長。実際の `ToSmf` / `RcpConverter.ToSmf` 実行結果ではない。
- **未確認:** upstream が今回の fixture に対して生成する event-track の track-name meta payload を含む完全な SMF byte 列の突合。
- **未確認:** RCP2/G36 の完全な fixture を生成して converter に通し、SMF byte 列を比較した実測。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- Glosa `tests/Glosa.Tests/RcpBuilder.cs`（`BuildRcp` / `BuildG36`）
- Glosa `src/Glosa.Core/Rcp/RcpConverter.cs`（Writer.Build / Convert / SmfTrack）
- [upstream rcm_converter.js（固定コミット）](https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_converter.js)


## 21. upstream の通常トラック名と End-of-Track の正確な生成（2026-12-17）

### 21.1 空 Memo の Track Name meta event

upstream 固定 commit の RCP2 parser は track memo を track header の36 bytes（buf.slice(index + 8, index + 44)）として読み、G36 parser も track header 内の36 bytesを track.memo として保持する。Glosa の RcpBuilder は両形式とも Text(t.Memo, 36) で Memo を格納し、Text はフィールドを ASCII space（0x20）で埋める。既定の memo = "" なら36 bytesすべてが空白になる。

upstream convertRcmToSeq の setMetaTrackName は makeMetaText(0x03, rawTrim(bytes, bitsTable[settings.trimTrackName])) を呼ぶ。既定 trimTrackName: 'both' は左右の空白を除去するため、空 Memo は長さ0のデータになる。makeMetaText は [0xff, kind, ...varNum(bytes.length), ...bytes] を返すので、tick 0 の空 Track Name は次の4 bytes。

`00 FF 03 00`

これは Glosa の通常 track が出力する空 track-name meta event と一致する。ただし、この結論は空 Memo が ASCII space padding された今回の RcpBuilder fixture に対するもの。Memo に文字があるケースでは trim 設定や文字コードを別途比較する必要がある。

### 21.2 upstream は通常トラックにも End-of-Track を追加する

upstream convertRcmToSeq の通常 track 処理は、全 extracted event の処理後に次を実行する。

- 残っている Note Gate があれば Note Off を追加し、必要な Gate 時間分 timestamp を進める。
- setEvent(smfTrack, timestamp, [0xff, 0x2f, 0x00]) で通常 track の End-of-Track を追加する。
- conductor track にも maxDuration の時刻で End-of-Track を追加する。

setEvent は同じ timestamp の event を配列へ push() する。通常 track では Track Name が最初に登録され、変換された MIDI/SysEx event の後に End-of-Track が登録される。A/B fixture は全 Step Time が0で Note Gate もないため、Track Name、SysEx、End-of-Track はすべて tick 0。よって順序は登録順のままになる。

**したがって、Section 20 の「upstream の通常 track に EOT がない」という扱いは誤りであり、ここで訂正する。** Glosa の SmfTrack.Encode() が通常 track の EOT を自動追加しないという確認結果は維持されるため、両実装には EOT の有無という差分がある。

### 21.3 A/B の upstream event-track body を再計算

空 Memo、ST=0、Note Gate なしという今回の条件に限り、upstream の通常 event-track body は次のとおり静的に導出できる。

**ケース A — OFF 中 D0 → E6 復帰 → D3**

upstream は OFF 中の D0 を無視する。復帰後の D3 は既定 Base 00 00 を使い、SysEx は F0 43 10 4C 00 00 40 7F F7。SMF body:

`00 FF 03 00 00 F0 08 43 10 4C 00 00 40 7F F7 00 FF 2F 00`

- Track Name: 4 bytes
- SysEx event: 11 bytes（delta 1 + F0 1 + length 1 + payload 8）
- End-of-Track: 4 bytes
- body length: 19 bytes（0x13）

**ケース B — OFF 中 D3 → E6 復帰 → D3**

upstream は最初の D3 を抑止し、復帰後の D3 だけを出力する。SMF body はケース A と同じ19 bytes。

Glosa は従来の静的導出どおり、ケース A は SysEx 1件、ケース B は SysEx 2件を出力し、通常 track に EOT を追加しない。

| ケース | upstream body | 現行 Glosa body | 差分 |
|---|---:|---:|---|
| A | 19 bytes（0x13） | 15 bytes（0x0F） | upstream の EOT 4 bytes |
| B | 19 bytes（0x13） | 26 bytes（0x1A） | Glosa の余分な SysEx 1件と upstream の EOT 4 bytes |

上記は通常 event-track body の比較であり、conductor track を含むSMF全体の完全一致を示すものではない。upstream conductor track は 4/4 Time Signature、Tempo、Key Signature（header に key がある場合）なども生成し得るため、Glosa の conductor body と同一視しない。

### 21.4 確度・未解決事項

- **確認済み（upstream source）:** RCP2/G36 の track Memo を Track Name meta event に変換する。既定 trim は左右の ASCII space を除去する。
- **確認済み（Glosa RcpBuilder source）:** 空 Memo は RCP2/G36 とも36 bytesの ASCII space padding。
- **静的導出:** 今回の空 Memo fixture の Track Name meta は `00 FF 03 00`。
- **確認済み（upstream source）:** 通常 track に EOT FF 2F 00 を追加し、Note Gate の残りがあれば EOT timestamp を進める。
- **確認済み（upstream source）:** 同一 timestamp のイベントは登録順に配列へ追加され、SMF writer は timestamp 順に出力する。
- **静的導出:** A/B の upstream 通常 event-track body は各19 bytes。実 converter を実行して採取した dump ではない。
- **訂正:** Section 20 の「upstream 通常 track に EOT がない」という記述は誤り。upstream は通常 track に EOT を追加する。Glosa は通常 track に自動追加しない。
- **未確認:** upstream と Glosa の conductor track を含む完全な SMF byte 列の実測比較。
- **未確認:** Memo に文字列がある場合の Shift-JIS byte 列・trim結果・Track Name meta の実出力比較。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- [upstream rcm_converter.js（固定コミット）](https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_converter.js) — convertRcmToSeq（track name / EOT）、setEvent、makeMetaText、rawTrim、convertSeqToSmf
- Glosa tests/Glosa.Tests/RcpBuilder.cs — Text、BuildRcp、BuildG36
- Glosa src/Glosa.Core/Rcp/RcpConverter.cs — 通常 track の SmfTrack.Encode()


## 22. conductor track の拍子・調性・初期Tempoの比較（2026-12-17）

### 22.1 入力ヘッダーの読み取り

upstream の固定 commit は RCP2 header から次を読み取る。
- Tempo: offset 0x1C1
- Beat Numerator: offset 0x1C2
- Beat Denominator: offset 0x1C3
- Key: offset 0x1C4

G36 header は次の位置。
- Tempo: offset 0x20C（UInt16 LE）
- Beat Numerator: offset 0x20E
- Beat Denominator: offset 0x20F
- Key: offset 0x210

Glosa の ReadRcp2 は Tempo（0x1C1）のみを Song に保持し、拍子（0x1C2/0x1C3）と Key（0x1C4）を読み取らない。ReadRcp3 も Tempo（0x20C）のみ保持し、拍子（0x20E/0x20F）と Key（0x210）を保持しない。Glosa Song にも Beat / Key のプロパティは存在しない。

### 22.2 Time Signature

upstream は既定値を 4/4 とし、header の beatN / beatD が正数で、beatD が2の累乗の場合だけ header 値を採用する。その後 makeMetaTimeSignature で FF 58 04 を出力する。4/4 の payload は次の7 bytes。

`FF 58 04 04 02 18 08`

tick 0 の delta time を含む場合:

`00 FF 58 04 04 02 18 08`

現行 Glosa Writer は conductor に Track Name、Memo、Tempo を登録するが、Time Signature meta event（type 0x58）を登録していない。入力 header の拍子値も保持しないため、現状はupstreamの拍子出力と一致しない。

### 22.3 Key Signature

upstream は header に key property が存在すれば convertKeySignature を通して Key Signature meta event（FF 59 02 sf mi）を追加する。RCP2/G36 parser はそれぞれ header key byte を読み取っているため、これらの形式では property が存在する。変換は下位4bitから -7..+7 の調号数 sf を求め、bit 4から major/minor（mi）を決める。

今回の RcpBuilder fixture は key byte を明示設定せずゼロ初期化しているため、upstream の値は C major（sf=0, mi=0）。tick 0 の event は:

`00 FF 59 02 00 00`

Glosa は RCP2 offset 0x1C4 / G36 offset 0x210 を Song に読み込まず、Writer に Key Signature 出力もない。したがって、少なくとも今回のゼロ初期化 fixture でもupstreamの C major meta event が欠落する。

### 22.4 初期TempoとTempo変更

Glosa Writer は Build の冒頭で tempo = song.Tempo > 0 ? song.Tempo : 120 を決め、conductor track に Tempo(0, tempo) を必ず登録する。正のBPMなら tick 0 に FF 51 03 と3-byte microseconds-per-quarter-note を出力する。

upstream は header Tempo を currentTempo の基準値として使用するが、conductor track の初期化時に tick 0 の Tempo meta event を登録しない。Tempo meta event は addTempoEvents 内で、イベントやglideにより currentTempo !== oldTempo となった tick に限って追加する。したがって、Tempo変更がない曲では header Tempo がSMFの明示的なTempo meta eventにならない。SMF player が規定の既定Tempo（120 BPM）を適用する場合、header Tempo が120以外の曲では再生TempoがGlosaと異なる可能性がある。

これはupstream sourceの実装上の事実であり、意図的な仕様かどうか、実際の再生機器・プレイヤーでどう扱われるかは別途確認が必要。なおTempo変更が tick 0 にある場合、upstreamは変更後Tempoが基準値と異なれば tick 0 にTempo meta eventを出す。

### 22.5 conductor track の tick 0 登録順

upstream の登録順は次のとおり。
1. Track Name（type 0x03）
2. Header Memo が存在する場合の Text（type 0x01）
3. Time Signature（type 0x58）
4. Header Key がある場合の Key Signature（type 0x59）
5. Tempo変更が tick 0 に発生し、基準Tempoから値が変わる場合の Tempo（type 0x51）
6. End-of-Track（timestamp = maxDuration）

Glosa の登録順は次のとおり。
1. Track Name（type 0x03）
2. 空でない Header Memo の Text（type 0x01）
3. 初期 Tempo（type 0x51、必ず tick 0）
4. Tempo変更イベント（該当tick）
5. End-of-Track（timestamp = _longest）

同一tickの並びは、upstream setEvent の配列追加順と Glosa SmfTrack の登録順に基づく。今回の主な差は、Glosa側にTime Signature / Key Signatureがなく、初期Tempoが常にある一方、upstream側は初期Tempoを常に出すわけではない点。

### 22.6 EOT timestamp と長さ

upstream は各通常trackの処理で算出した timestamp の最大値を maxDuration に保持し、conductor EOTを maxDuration に置く。Glosa は各通常trackの終了 tick の最大値を _longest に保持し、conductor EOTを _longest に置く。通常の正のStep Timeで、track選択・loop展開が同じなら同じ設計目的だが、未知イベントのStep Time保持、TrackEndなし時のNote Gate処理など既知の差分があるため、すべてのfixtureでtimestampが一致するとまでは言えない。

### 22.7 今回の既定 RcpBuilder fixture で予測される差分

RcpBuilder の既定値は Tempo=120、RCP2/G36 の拍子フィールドは4/4、Key byteはゼロ初期化。空タイトル・空Memo・Tempo変更なし・duration=0のconductor trackを想定すると:

- upstream は tick 0 に空 Track Name、4/4 Time Signature、C major Key Signature、Header Tempo由来のTempo meta eventを出す（制御ファイル由来SysExがある場合はSection 25のsetup tempo分岐）。EOTはmaxDuration。
- Glosa は tick 0 に空 Track Name、Tempo=120、tick 0 EOTを出す。Time Signature / Key Signatureは出さない。

upstream conductor body（同tick登録順）:
`00 FF 03 00 00 FF 58 04 04 02 18 08 00 FF 59 02 00 00 00 FF 2F 00`

Glosa conductor body:
`00 FF 03 00 00 FF 51 03 07 A1 20 00 FF 2F 00`

いずれも source からの静的導出であり、converterを実行して採取したdumpではない。RcpBuilderのTimeBase/Tempoやtrack eventを変更したケースでは再計算が必要。

### 22.8 確度・未解決事項

- **確認済み（upstream source）:** RCP2/G36 headerからTempo・拍子・Keyを読み取る。
- **確認済み（Glosa source）:** RCP2/G36 headerからTempoは読むが、拍子・KeyはSongに保持しない。
- **確認済み（upstream source）:** Time Signatureは妥当なheader値、または既定4/4から生成する。Keyがある場合はKey Signatureを生成する。
- **確認済み（Glosa source）:** conductor trackにTime Signature / Key Signatureを生成しない。
- **確認済み（source）:** Glosaはtick 0に初期Tempoを必ず登録する。upstreamはTempo変更が起きたtickにのみTempo metaを登録する。
- **静的導出:** 既定RcpBuilder fixtureのconductor bodyはupstream 22 bytes、Glosa 15 bytes。実converter出力ではない。
- **未確認:** RCP2/G36の実ファイルと代表的SMF playerで、header Tempoが120以外かつTempo変更なしの場合の実再生速度。
- **Section 25で訂正:** upstreamが初期Tempo metaを省略するという前提は誤り。通常経路ではtick 0にHeader Tempo由来のmeta eventを出力する。
- **未確認:** 拍子の不正値・境界値・Keyの全値について、実ファイルまたは既存テストで期待される仕様。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- upstream rcm_converter.js（固定コミット）— RCP2/G36 header parsing、conductor initialization、addTempoEvents、convertKeySignature、makeMetaTimeSignature、makeMetaTempo
- Glosa src/Glosa.Core/Rcp/RcpConverter.cs — Song、ReadRcp2、ReadRcp3、Writer.Build、AddTempoChanges
- Glosa tests/Glosa.Tests/RcpBuilder.cs — RCP2/G36 header defaults


## 23. Key Signature の全値変換と Header Key / Track KeyShift の区別（2026-12-17）

### 23.1 Header Key byte の読み取り位置

upstream parser は RCP2 / G36 とも Header Key byte を必ず読み取り、rcm.header.key に格納する。
- RCP2: offset 0x1C4（1 byte）
- G36: offset 0x210（1 byte）

RCP2/G36 の convertRcmToSeq は header に key property が存在すれば Key Signature meta event を追加する。両parserは property を常に設定するため、通常のRCP2/G36では Key Signature event が常に生成対象になる。Key byte 0 は C major を意味する。

Glosa ReadRcp2 / ReadRcp3 はこれらの offset を読み取らず、Song に Header Key を保持しない。Writer に Key Signature meta event の生成処理もない。Section 22で記録した欠落は、Key byteがゼロの既定fixtureだけでなく、RCP2/G36のHeader Key全般に及ぶ。

### 23.2 upstream の変換式

upstream convertKeySignature(value) は次の式を使う。

- tmp = value & 0x0F
- sf = tmp < 8 ? tmp : 8 - tmp
- mi = (value & 0x10) === 0 ? 0 : 1
- 出力: FF 59 02 (sfを符号付き1 byte化) mi

SMF Key Signature meta event の sf は -7..+7 の五度圏調号数、mi は 0=major / 1=minor。下位4 bitの値は次のように変換される。

| Header Key 下位4 bit | sf | Major | Minor |
|---:|---:|---|---|
| 0x0 | 0 | C major | A minor |
| 0x1 | +1 | G major | E minor |
| 0x2 | +2 | D major | B minor |
| 0x3 | +3 | A major | F# minor |
| 0x4 | +4 | E major | C# minor |
| 0x5 | +5 | B major | G# minor |
| 0x6 | +6 | F# major | D# minor |
| 0x7 | +7 | C# major | A# minor |
| 0x8 | 0 | C major | A minor |
| 0x9 | -1 | F major | D minor |
| 0xA | -2 | Bb major | G minor |
| 0xB | -3 | Eb major | C minor |
| 0xC | -4 | Ab major | F minor |
| 0xD | -5 | Db major | Bb minor |
| 0xE | -6 | Gb major | Eb minor |
| 0xF | -7 | Cb major | Ab minor |

bit 4が1ならminor、0ならmajor。bit 5～7は式で参照されないため無視される。したがって、全256 byte値は下位5 bitだけで16個のsf/mi組合せへ畳み込まれる。式中のsf範囲は常に-7..+7に収まり、入力byteの上位bitによる追加検証・拒否は行われない（console.assertは整数性とsf範囲を確認するだけ）。

例:
- Header Key 0x00 → `00 FF 59 02 00 00`（C major）
- Header Key 0x10 → `00 FF 59 02 00 01`（A minor）
- Header Key 0x07 → `00 FF 59 02 07 00`（C# major）
- Header Key 0x0F → `00 FF 59 02 F9 00`（Cb major、sf=-7）
- Header Key 0xFF → 下位5 bitが0x1Fなので `00 FF 59 02 F9 01`（Cb minor）。上位bitは無視される。

### 23.3 Header Key と Track KeyShift は別フィールド

upstream RCP2 parser:
- Header Key: rcm.header.key = header byte 0x1C4
- Track KeyShift: track.keyShift = track header byte +5

upstream G36 parser:
- Header Key: rcm.header.key = header byte 0x210
- Track KeyShift: track.keyShift = track header byte +7

Glosa RcpBuilderも別々に設定する。
- RCP2 Header Key: builder側で既定ゼロ。今回確認したBuilder APIにHeader Key設定プロパティはない。
- G36 Header Key: 同じく既定ゼロで、Builder APIにHeader Key設定プロパティはない。
- RCP2 Track KeyShift: Track(..., keyShift: ...) がtrack header +5へ書き込まれる。
- G36 Track KeyShift: Track(..., keyShift: ...) がtrack header +7へ書き込まれる。

Glosa parser は Track KeyShift を読み取り、WriterはPlayBiasと組み合わせてノート番号を移調する。これはHeader KeyからKey Signature meta eventを作る処理とは別の機能である。Glosaの既存テスト KeyShiftAndPlayBiasMoveNotesButNotARhythmTrack は、Track KeyShiftとPlayBiasによるノート移調を検証しているが、Header Key Signatureを検証するものではない。

### 23.4 MCPからRCPへの変換との境界

upstream parseMcp内にはMCP固有のKey番号（C-B major 0-11、Am-G#m 12-23、異名同音の追加値24-29）をRCP Key byteへ変換する convertKeyMcpToRcp がある。これはMCP入力をRCP相当のKey表現へ正規化する処理であり、RCP2/G36 Header Key byteをSMF Key Signatureへ変換する convertKeySignature とは別段階・別関数である。MCPのキー番号をRCP2/G36 Header Key byteとして直接解釈してはならない。

### 23.5 確度・未解決事項

- **確認済み（upstream source）:** RCP2 offset 0x1C4 / G36 offset 0x210 のHeader Key byteを読み取る。
- **確認済み（upstream source）:** RCP2/G36ではHeader Key propertyが常に設定され、Key Signature meta eventを生成する。
- **確認済み（upstream source）:** 下位4 bitからsf=-7..+7、bit 4からmajor/minorを決定し、bit 5～7は無視する。
- **確認済み（Glosa source）:** Header Keyは読み取らず、Songにも保持せず、Key Signature meta eventも出力しない。
- **確認済み（Glosa source / tests）:** Track KeyShiftとPlayBiasは別途ノート番号へ適用される。既存テストはこの移調経路を対象にする。
- **静的導出:** 表の全16パターンと代表byte列はconvertKeySignature式から導出。upstream converter実行結果ではない。
- **未確認:** 各RCP2/G36アプリケーションがHeader Key byteの全値をどのようにUI表示・保存するか。upstream変換式の機械的対応が、すべての作成ソフトの意味づけと一致するかは別途検証が必要。
- **未確認:** Header Key byteのbit 5～7が実ファイルで予約値なのか、単にupstreamが無視しているのか。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- upstream rcm_converter.js（固定commit）— parseRcp、parseG36、convertKeySignature、convertKeyMcpToRcp
- Glosa src/Glosa.Core/Rcp/RcpConverter.cs — ReadRcp2、ReadRcp3、Track.KeyShift、Writerのノート移調
- Glosa tests/Glosa.Tests/RcpBuilder.cs — RCP2/G36 Track KeyShift header offsets
- Glosa tests/Glosa.Tests/RcpConverterTests.cs — KeyShiftAndPlayBiasMoveNotesButNotARhythmTrack


## 24. Time Signature の境界値・不正値とフォールバック（2026-12-17）

### 24.1 Header 読み取り位置と幅

upstream parseRcp / parseG36:
- RCP2: beatN = offset 0x1C2、beatD = offset 0x1C3。各UInt8。
- G36: beatN = offset 0x20E、beatD = offset 0x20F。各UInt8。

従って入力可能なraw値は各0..255。両形式で値幅・解釈は同じ。

### 24.2 初期Time Signature採用条件

upstream convertRcmToSeqの初期値は常に4/4。次の条件をすべて満たすときだけheader値を採用する。

1. beatN > 0
2. beatD > 0
3. beatDが2の累乗（bit判定: (beatD & (beatD - 1)) === 0）

条件を満たさない場合、分子・分母の両方を4/4へフォールバックする。片方だけ有効値として採用する動作ではない。

byte範囲内で採用される分母は1, 2, 4, 8, 16, 32, 64, 128。分子は1..255。分母1も実装上は有効（2の0乗）である。分母256はbyteに格納できない。

### 24.3 境界値の判定表（upstream sourceからの静的導出）

| beatN | beatD | 初期拍子 | 理由 |
|---:|---:|---|---|
| 0 | 4 | 4/4 | 分子0 |
| 4 | 0 | 4/4 | 分母0 |
| 0 | 0 | 4/4 | 両方0 |
| 1 | 1 | 1/1 | 分母1は2の累乗 |
| 3 | 2 | 3/2 | 有効 |
| 4 | 4 | 4/4 | 有効・既定値 |
| 6 | 8 | 6/8 | 有効 |
| 7 | 16 | 7/16 | 有効 |
| 255 | 128 | 255/128 | byte最大分子・最大有効分母 |
| 4 | 3 | 4/4 | 分母3は2の累乗でない |
| 4 | 6 | 4/4 | 分母6は2の累乗でない |
| 4 | 127 | 4/4 | 分母127は2の累乗でない |
| 4 | 255 | 4/4 | 分母255は2の累乗でない |

採用値はmakeMetaTimeSignature(numer, denom)へ渡され、SMF bytesは:
- FF 58 04
- numerator
- log2(denominator)
- 18
- 08

例えば:
- 1/1 → `00 FF 58 04 01 00 18 08`
- 3/2 → `00 FF 58 04 03 01 18 08`
- 6/8 → `00 FF 58 04 06 03 18 08`
- 255/128 → `00 FF 58 04 FF 07 18 08`
- 無効値（例: 4/3）→ 4/4の `00 FF 58 04 04 02 18 08`

### 24.4 makeMetaTimeSignature側の検査

upstream helperはnumerが整数、denomが整数かつ2の累乗であることをconsole.assertで確認し、denomのlog2をSMFのdd byteへ格納する。ここではnumer > 0やnumer <= 255を別途検証しない。ただし通常のHeader経由では値がUInt8であり、上流の初期拍子採用条件でnumer > 0が保証される。

このため、Header経由の通常値はSMFの1 byte numeratorに収まる。helperを他の内部経路から直接呼ぶケースは別だが、関数はconvertRcmToSeq内のローカル関数であり外部APIではない。

### 24.5 Glosaとの比較

Glosa ReadRcp2 / ReadRcp3はTempoだけをSongへ保持し、beatN/beatDを読み取らない。Songにも拍子情報のフィールドがなく、Writerは初期Time Signature meta eventを生成しない。

従って:
- upstream: 有効なHeader拍子ならその値、不正・ゼロ値なら4/4をtick0に出力。
- Glosa: Header拍子の内容にかかわらず、Time Signature meta eventを出力しない。

Glosa RcpBuilderの既定ヘッダーはRCP2/G36とも4/4をセットする。今回確認したBuilderにはHeaderの分子・分母を変更する公開プロパティがないため、境界値fixtureを作るには生成後byte列のHeader offsetを書き換えるか、Builderを変更する必要がある。後者は今回の調査許可範囲外なので行っていない。

### 24.6 可変拍子推定との区別

upstreamの初期Header拍子出力はsettings.metaTimeSignatureの条件外で常に実行される。一方、曲中のStep Timeから拍子変化を推定して追加する処理はsettings.metaTimeSignatureがtrueの場合のみ実行される（defaultSettingsではtrue）。

この推定処理は初期拍子を基準にし、分母候補を初期分母から16まで2倍ずつ調べる。初期分母が16より大きい場合、このループは候補を一つも調べない。これはHeader初期拍子の採否条件とは別の挙動であり、たとえば有効なHeader 4/32を4/4へ戻す処理ではない。初期4/32は出力されるが、その後の可変拍子推定候補が空になる、という区別が必要。

### 24.7 確度・未解決事項

- **確認済み（upstream source）:** RCP2/G36のbeatN/beatDは各1 byteで、上記offsetから読み取る。
- **確認済み（upstream source）:** beatN>0、beatD>0、beatDが2の累乗の場合だけヘッダー拍子を採用し、それ以外は4/4。
- **確認済み（upstream source）:** 分母1および128は実装上有効。分子255も採用される。
- **確認済み（Glosa source）:** Header拍子を保持せず、Time Signature meta eventも出力しない。
- **静的導出:** 表中の境界ケースとSMF bytesは条件式・meta event生成式からの計算。converter実行結果ではない。
- **未確認:** 実際のRCP/G36作成ソフトやプレイヤーが1/1、255/128等の極端な値をどのように表示・再生するか。実装が受理することは、実ファイルで一般的・音楽的に妥当であることを意味しない。
- **未確認:** 不正値を持つ実ファイルの実例・作成ソフトの保存動作。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- upstream rcm_converter.js（固定commit）— parseRcp、parseG36、convertRcmToSeq初期Time Signature、makeMetaTimeSignature、settings.metaTimeSignatureによる推定処理
- Glosa src/Glosa.Core/Rcp/RcpConverter.cs — ReadRcp2、ReadRcp3、Writer
- Glosa tests/Glosa.Tests/RcpBuilder.cs — 既定beatN/beatD設定とBuilderのHeader仕様


## 25. Header Tempo と SMF 初期Tempo meta eventの再確認・境界値（2026-12-17）

### 25.1 Section 22の訂正

Section 22の「upstreamはHeader Tempoを内部baselineとして使い、Tempo変更がなければ初期Tempo meta eventを出力しない」という記述は誤り。固定upstream commit e7970973908ae2e49a64754a61fb1c395279f586 の convertRcmToSeq を分岐全体で再確認した結果、upstreamは通常経路でtick 0に初期Tempo meta eventを出力する。

- 制御ファイル由来SysExがない場合: tick 0に makeMetaTempo(usecPerBeat) を出力。
- 制御ファイル由来SysExが存在するが、最適化後のSysExが空の場合: 同じくtick 0に makeMetaTempo(usecPerBeat) を出力。
- 制御ファイル由来SysExが存在し、最適化後のSysExもある場合: SysEx送信中の必要テンポを計算し、tick 0に max(maxUsecPerBeat, usecPerBeat) のテンポを出力。送信に遅いテンポが必要だった場合（maxUsecPerBeat > usecPerBeat）は、SysEx列の後に元のHeader Tempoへ戻すTempo meta eventを出力する。

従って、通常の「Tempo変更イベントなし」ケースでも初期Tempoは出力される。Section 22の該当記述・未解決事項はこのSection 25の内容で置き換える。

### 25.2 Header Tempoの読み取り幅

- RCP2: offset 0x1C1、UInt8（0..255）。
- G36: offset 0x20C、UInt16 LE（0..65535）。

upstreamは usecPerBeat = 60,000,000 / header.tempo を計算する。parseRcp / parseG36の該当箇所ではTempoが0かどうかの検証・補正は見当たらない。

Glosa:
- RCP2は同じoffsetからbyteとして読み取る。
- G36は同じoffsetからUInt16 LEとして読み取る。
- Writerは song.Tempo > 0 ? song.Tempo : 120 とし、0なら120 BPMへフォールバックする。

### 25.3 初期Tempo meta eventの生成

upstream makeMetaTempo:
- usecPerBeatを整数に切り捨て（Math.trunc）。
- 32-bit unsigned big-endian相当のbyte列を作成。
- SMF Tempo meta eventには下位3 byteだけを出力（FF 51 03）。

SMF Tempo meta eventの格納幅は24 bit（1..0xFFFFFFが有効な正の値）。upstream helperはusecPerBeatの有限性や24-bit範囲をassertしていない。32-bit値から下位3 byteを切り出すため、24 bitを超えた値は下位24 bitへ折り返す形になる。

Glosa SmfTrack.Tempo:
- usec = 60,000,000 / max(4, bpm) を整数除算。
- 4 BPM未満は4 BPMとして出力。
- 4 BPMなら15,000,000 usecで24 bit範囲内。
- Header Tempoが0なら前段で120 BPMへ置換される。

### 25.4 低Tempo・ゼロTempoの境界値

静的計算（upstreamのmakeMetaTempoが出力する下位24 bit）:

| Header Tempo (BPM) | 理論usec/quarter | upstream Tempo bytes（下位24 bit） | Glosaの扱い |
|---:|---:|---|---|
| 0 | Infinity | 00 00 00相当（Uint32変換時） | 120 BPMへfallback |
| 1 | 60,000,000 | 93 87 00（下位24 bit） | 4 BPMへclamp |
| 2 | 30,000,000 | C9 C3 80（下位24 bit） | 4 BPMへclamp |
| 3 | 20,000,000 | 31 2D 00（下位24 bit） | 4 BPMへclamp |
| 4 | 15,000,000 | E4 E1 C0 | 4 BPM |
| 120 | 500,000 | 07 A1 20 | 120 BPM |
| 255 | 約235,294 | 03 96 FE | 255 BPM |

注: 0 BPM行はusecPerBeatがInfinityとなり、makeMetaTempoのconsole.assert(Number.isFinite(...))に違反する。DataView.setUint32へInfinityを渡した場合のECMAScript数値変換は0となるため、下位3 byteは00 00 00となると推定される。実converter実行はしていない。SMF Tempo=0は通常の有効なTempo値ではない。

1～3 BPMは理論usec/quarterがSMF 24-bit上限0xFFFFFF（16,777,215）を超える。upstreamは下位24 bitを出力するため、入力BPMに対応する正しいusec値を保持できない。Glosaは4 BPMへclampするので、異なるが少なくとも24-bit範囲内のTempo値を生成する。RCP2/G36のHeader Tempo byte幅としては1～3も表現可能だが、SMFへの直接表現には制限がある。

### 25.5 Tempo変更イベントの意味と差

upstream RCP EVENT.TEMPO:
- vel=0: 通常Tempo変更。target = trunc(headerTempo * gt / 64)。
- vel!=0: Tempo graduation。headerTempoを基準にtargetを計算し、段階的に更新。
- currentTempoが変わったtickだけTempo meta eventを出力する。
- 初期Tempo meta eventはこの変更イベント処理とは別にtick 0で出力される。

Glosa:
- Cmd.Tempoでgt>0の場合に変更を記録。
- AddTempoChangesはcurrent=baseTempoから始め、target = baseTempo * gt / 64。
- velに応じてglide stepsを生成し、currentが変化したtickだけTempo meta eventを出力。
- Writer初期化時にtick 0のTempoを常に出力する。

このため、通常範囲のHeader Tempoに関しては「初期Tempoが出ない」という差はない。残る比較対象は、SysEx setup measureによる一時的なTempo slowdown、0/1～3 BPMの境界値、Tempo変更の端数・glide時刻丸め等である。

### 25.6 確度・未解決事項

- **確認済み（upstream source）:** SysEx setup branch以外ではtick 0にHeader Tempo由来のTempo meta eventを出力する。
- **確認済み（upstream source）:** SysEx setup branchでもtick 0にテンポを出力し、必要ならSysEx送信後に元Tempoへ戻す。
- **確認済み（Glosa source）:** Writerは初期Tempoをtick 0に出力する。0以下は120 BPMへfallbackし、4 BPM未満はSMF Tempo生成時に4 BPMへclamp。
- **確認済み（format width）:** SMF Tempo meta eventの値は3 byte。
- **静的導出:** 0～4 BPMの計算値・下位24 bit列はソース式からの計算であり、converter実行結果ではない。
- **未確認:** Header Tempo 0、1～3が実際のRCP/G36作成ソフトで有効値として使われるか。形式上格納できることと、ソフトウェア仕様上有効であることは別。
- **未確認:** SysEx setupがある実ファイルでの再生時タイミング・実機挙動。
- **未確認:** 低Tempoの下位24 bit折り返しがupstreamの意図か、単なる範囲未検査による結果か。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- upstream rcm_converter.js（固定commit）— parseRcp、parseG36、convertRcmToSeqのusecPerBeat、SysEx setup分岐、addTempoEvents、makeMetaTempo
- Glosa src/Glosa.Core/Rcp/RcpConverter.cs — ReadRcp2、ReadRcp3、Writer初期Tempo、Cmd.Tempo、AddTempoChanges、SmfTrack.Tempo


## 26. 外部制御ファイルSysExのsetup measure・送信間隔・Tempo制御（2026-12-17）

### 26.1 upstreamが外部制御ファイルを読む経路

固定upstream commit e7970973908ae2e49a64754a61fb1c395279f586 の parseRcm は、RCP/G36/MCPを解析した後、次の順で外部制御ファイル名を調べる。

1. MTD
2. CM6
3. GSD
4. GSD2

ignoreCtrlFile=trueなら読み込み処理を中断する。ファイル名が存在するのに controlFileReader が渡されていない場合は例外。readerでファイルを読み、各形式専用converterでSysEx配列へ変換する。ファイルが見つからない場合、または形式が不正な場合も例外となる。

RCP2 HeaderにはCM6ファイル名（0x1C6..0x1D5）とGSDファイル名（0x1D6..0x1E5）がある。G36 HeaderにはCM6（0x298..0x2A7）、GSD（0x2A8..0x2B7）、GSD2（0x2B8..0x2C7）がある。MTDファイル名はMCP parser側のフィールドであり、今回対象のRCP2/G36のHeaderにはない。

制御ファイルの変換:
- CM6/MTD: MT-32/CM-64向けRoland DT1 SysEx群。
- GSD/GSD2: GS向けRoland DT1 SysEx群。
- MTDが存在する場合、setup構築時はCM6のSysEx群ではなくMTD側を採用する（コード上はelse-if）。RCP2/G36では通常MTD filename自体を持たない。
- GSDとGSD2は両方存在すれば両方追加される。

### 26.2 SysExの順序とReset

defaultSettings:
- resetBeforeCtrl=true
- optimizeCtrl=true
- extraSysexWait=true
- ignoreCtrlFile=false

生成順序:
1. GSDまたはGSD2がある場合、resetBeforeCtrl=trueならGS Resetを追加。
2. GSD SysEx群。
3. GSD2 SysEx群。
4. MTDまたはCM6がある場合、resetBeforeCtrl=trueならMT-32/CM-64 Resetを追加。
5. MTD群、またはMTDがなければCM6群。

GS Reset bytes: F0 41 10 42 12 40 00 7F 00 41 F7
MT-32/CM-64 Reset bytes: F0 41 10 16 12 7F 00 00 00 01 F7

optimizeCtrl=trueの場合、isSysExRedundantで不要と判定されたSysExを除外する。判定対象は主にRoland DT1（manufacturer 41、device 10、command 12）で、MT-32/CM-64およびGSの初期値テーブルとpayloadを比較する。初期値と一致するメッセージは除外される。checksum不正のDT1も関数上はredundant=trueとして除外される。Roland DT1以外はこの最適化対象ではない。

最適化後のSysEx配列が空ならsetup measureは作られず、通常のtick 0初期Tempoだけが出力される。

### 26.3 setup measureの長さ

calcSetupMeasureTick(beatN, beatD, timeBase, minTick)の計算:

- requiredTick = (3/4または6/8ならtimeBase*3、それ以外はtimeBase*4)
- unit = beatN * timeBase * 4 / beatD（1小節のtick数）
- setupTick = unit * trunc(requiredTick / unit)
- setupTickがrequiredTickまたはminTickより小さい間、unitを加算する。
- 呼び出し元のminTickはSysEx件数。従って各SysExに最低1 tickを割り当てられるよう、setupTick >= SysEx件数も保証する。

例（timeBase=48）:
| 拍子 | 1小節unit | requiredTick | SysEx件数が少ない場合のsetupTick |
|---|---:|---:|---:|
| 4/4 | 192 | 192 | 192 |
| 3/4 | 144 | 144 | 144 |
| 6/8 | 144 | 144 | 144 |
| 2/4 | 96 | 192 | 192（2小節） |
| 7/8 | 168 | 192 | 336（2小節） |
| 5/4 | 240 | 192 | 240（1小節） |

SysEx件数がsetupTickを超える場合は、setupTickを小節単位で増やす。例: timeBase=48、4/4、SysEx 193件なら192では不足するため384 tick。3/4または6/8で145件なら288 tick。

### 26.4 各SysExの送信所要時間

spaceEachSysExは各メッセージについて次を計算する。

- UART送信時間: SysEx byte length * 10 bits * 1,000,000 / 31,250 microseconds（1 byteあたり0.32 ms）。
- 上記に機種固有の追加待ち時間を加算。
- 各SysExの時間比に応じてsetupTickを配分し、各メッセージに最低1 tickを割り当てる。
- tick合計がsetupTickを超える場合は、usecPerBeatが最小のメッセージからtickを減らす。
- tick合計がsetupTick未満なら、usecPerBeatが最大のメッセージ群へtickを加え、可能な限りsetupTick全体を使う。
- 各メッセージのusecPerBeat = usec * timeBase / tick。

追加待ち時間（コード上の条件）:
- MT-32/CM-64（model 0x16）でAll Parameters Reset（addrH=0x7F）:
  - extraSysexWait=true（isOldMt32として渡される）なら420 ms。
  - falseなら50 ms。
  - upstreamコメントはMT-32 Ver.1.07で420 msが必要と確認した旨を記載。
- MT-32/CM-64の通常DT1:
  - addrHが0x01..0x20かつextraSysexWait=trueなら40 ms。
  - それ以外は20 ms。
- GS（model 0x42）のGS Reset（address 40 00 7F）: 50 ms。
- GSの通常DT1: 20 ms。
- これら以外のmodel/addressはこの関数で特別な待ち時間を追加しない。

### 26.5 Tempo slowdownと演奏開始位置

最適化後SysExが1件以上ある場合:

1. 全SysExのusecPerBeat最大値 maxUsecPerBeat を求める。
2. tick 0のTempoを max(maxUsecPerBeat, Header Tempo由来usecPerBeat) とする。必要な場合だけ通常より遅いTempoになる。
3. SysEx専用trackを作り、Track Nameは "SysEx from control file"。
4. 最初のSysExはtick 0。以降は各SysExに割り当てたtick間隔で配置。
5. SysExの累積tickはsetupTickになる。
6. maxUsecPerBeat > 元Tempo由来usecPerBeatなら、累積tick位置で元Tempoへ戻すTempo meta eventを出す。
7. 通常の各演奏trackは startTime + stShift から開始し、startTimeはsetupTickだけ進められる。
8. SysEx専用trackのEOTはstartTime（setupTick）。これにより演奏trackの開始前にsetup measureを置く。

Tempo slowdownが不要ならtick 0はHeader Tempoのままで、復帰Tempo eventは追加されない。Tempo slowdownが必要ならtick 0で遅くし、setupTickで元に戻してから通常trackの演奏を開始する。

### 26.6 Glosaとの差

Glosa RcpConverter.ToSmfは入力RCP2/G36のbyte列を受け取るが、upstreamのような外部controlFileReader引数を持たない。ReadRcp2/ReadRcp3はHeaderのCM6/GSD/GSD2ファイル名領域をSongへ取り込んでいない。Writer.Buildにも制御ファイル読み込み、制御ファイル由来SysEx track、setup measure挿入、setup用Tempo slowdownの処理はない。

Glosaが読み込むHeader内のUser Exclusiveテンプレート（RCP2 0x406、G36 0xB18）や、トラック内のTrackExclusive/Roland/Yamahaイベントは別機能であり、外部CM6/GSD/GSD2から生成するsetup SysEx群とは同じではない。

Glosaの再生機能にはPort Map設定に応じて曲開始前に出力機器のResetを送る機能がREADMEに記載されているが、これは出力機器側のResetであり、RCP/G36に添付されたCM6/GSD/GSD2の内容を読み込んでSMFへsetup measureとして挿入する処理とは区別する。

### 26.7 確度・未解決事項

- **確認済み（upstream source）:** RCP2/G36の外部制御ファイル名フィールド、reader呼び出し、SysEx生成、順序、reset、最適化、setupTick、送信時間配分、Tempo制御、通常trackの開始tick。
- **確認済み（Glosa source）:** ToSmf APIとReadRcp2/ReadRcp3/Writerには外部control file読込・setup measure挿入経路がない。UserExclusiveとTrackExclusiveは別経路。
- **静的導出:** timeBase=48の拍子別setupTick例はcalcSetupMeasureTickの式から計算。実converterでの出力検証はしていない。
- **未確認:** Glosa全体の別コンポーネントで、RCP/G36の添付CM6/GSD/GSD2を独立して読み込む経路が存在するか。今回確認したRcpConverter内には存在しない。
- **未確認:** 31,250 bps・10 bit/byteの送信時間と機種別追加待ちが、全対象機器・全個体で適切か。upstreamコメントで特定のMT-32 Ver.1.07についての確認記載はあるが、他機種全般の実機検証を意味しない。
- **未確認:** 最適化でchecksum不正DT1を除外する挙動が意図された仕様か。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- upstream rcm_converter.js（固定commit）— defaultSettings、parseRcm、parseRcp、parseG36、convertRcmToSeq、calcSetupMeasureTick、spaceEachSysEx
- upstream rcm_ctrl_converter.js（固定commit）— convertMtdToSysEx、convertCm6ToSysEx、convertGsdToSysEx、isSysExRedundant
- Glosa src/Glosa.Core/Rcp/RcpConverter.cs — ToSmf、ReadRcp2、ReadRcp3、Writer.Build、UserExclusive/TrackExclusive処理
- Glosa README.md — Port Mapによる曲開始前Resetの説明


## 27. CM6/MTD/GSD制御ファイルのSysEx展開と初期値フィルター（2026-12-17）

### 27.1 CM6 / MTDから生成するMT-32系SysEx

固定upstream commit `e7970973908ae2e49a64754a61fb1c395279f586` の `rcm_ctrl_converter.js` は、MTDとCM6で異なるファイル内offsetを使い、Roland model ID `0x16`（MT-32/CM-64系）のDT1 SysExへ展開する。

| 項目 | MTD | CM6 |
|---|---:|---:|
| 必要最小ファイル長 | 0x4FE0 | 0x5843 |
| System Area | 0x0080 / 0x17 bytes | 0x0080 / 0x17 bytes |
| Patch Temporary Area | 0x00A0 / 0x90 bytes | 0x00A0 / 0x90 bytes |
| Rhythm Setup Temporary | 0x0130 / 0x100 bytes | 0x0130 / 0x100 bytes |
| 追加Rhythm Setup | なし | 0x0230 / 0x54 bytes |
| Timbre Temporary | 0x0230 / 8×0xF6 bytes | 0x0284 / 8×0xF6 bytes |
| Timbre Memory | 0x0FE0 / 64×0xF6 bytes | 0x0E34 / 64×0xF6 bytes |
| Patch Memory | 0x09E0 / 8×0x80 bytes | 0x0A34 / 8×0x80 bytes |
| PCM領域 | なし | あり |

生成数をコードのpush/loopから数えると、MTDは83 SysEx、CM6は102 SysEx。CM6のPCM領域はPatch Temporary 1、Patch Memory 16、System Area 1の計18 SysExを追加する。MTDの `UserPatch` offset `0x0DE0` はpos定義に存在するが、このconverter内で参照されず、SysEx出力にも使われていない。

ファイル検査では、先頭の `COME ON MUSIC`、識別位置の `R `、機種文字列 `MT-32` または `CM-64`、および最小長を確認する。不一致ならnullを返す。CM6/MTDを識別するための別々のsignature文字列ではなく、両方に共通の機種名検査を使う。

### 27.2 GSD / GSD2から生成するGS SysEx

`convertGsdToSysEx` はGSDとGSD2の双方に使われる同じ変換関数。最小長は `0x0A71` bytes。先頭の `COME ON MUSIC` と `GS CONTROL 1.0` を検査し、Roland model ID `0x42` のDT1へ変換する。

生成項目:
- Master Tune: 1 SysEx（4 bytes）。
- Master Volume / Master Key Shift / Master Panpot: 3 SysEx。
- Reverb: 7 SysEx。
- Chorus: 8 SysEx。
- Voice Reserve: 1 SysEx（複数offsetから16値を集約）。
- 16 PartのPatch Parameter: 各Partを224 nibbleへ変換し、128 nibbleずつ2 packetに分割するため32 SysEx。
- 2 Drum Setup: 各SetupからLevel / Panpot / Reverb / Chorusを上下64値に分けて各2 packetにし、計16 SysEx。

合計68 SysEx。Patch ParameterではTone Number、受信スイッチ、MIDI channel、Mono/Poly等、Key Shift、Part Level/Pan、各種Send/Controller/Destination Controllerをnibble化する。GSDの元データ順と異なるRx switch offset順を明示的に並べ替える処理がある。コメント上、Master Fine Tune / Master Course Tuningは未実装（universal SysEx追加の必要性を疑問として残している）。

### 27.3 DT1生成とchecksum

MT-32系とGS系の生成共通処理は次の構造:
- `F0 41 10 model 12 addrH addrM addrL data... checksum F7`
- checksum = `(0x80 - (sum(address bytes + data bytes) & 0x7F)) & 0x7F`

したがって変換結果はRoland DT1形式で、各data byte群に対してchecksumを計算している。GSD Patch Parameterは1 Partにつき2 packetに分割され、2 packet目はaddress middleを1増やす。CM6/MTDは各領域を指定addressへ割り当て、領域単位でpacketを生成する。

### 27.4 isSysExRedundantの判定条件

`isSysExRedundant(bytes)` は次の順に判定する。

1. 引数がF0開始・F7終端でなければ例外。
2. lengthが10以下ならredundantではない（false）。
3. Manufacturer IDがRoland `0x41`、Device IDが`0x10`、CommandがDT1 `0x12` でなければ対象外（false）。
4. address 3 byteのいずれかが7-bit範囲外なら対象外（false）。
5. checksumが不正ならredundant（true）として除外。
6. model IDに初期値テーブルがなければfalse。
7. addressHに対応するpageがなければfalse。
8. `index=(addrM<<7)|addrL` からpayload長分の初期値を取り出す。テーブルから得た長さがpayload長と一致しなければfalse。
9. payloadの全byteが初期値と一致すればtrue。1 byteでも異なればfalse。

初期値テーブルはMT-32/CM-64 model `0x16` と、GS（SC-55 after GS reset）model `0x42` を持つ。GS Part Parameterは、Part 1～16のRx ChannelやMode等の初期値を生成している。テーブルの `0x80` は「そのaddressは比較対象として定義しない」領域を示すための値で、通常の7-bit SysEx data byteとは一致しない。テーブル値が存在しない範囲やpayload長が一致しない場合は、推測で除外せず保持する。

この最適化は「同じSysExが以前に送られたか」を追跡する重複排除ではない。固定された機種初期状態との一致判定であり、同一内容のDT1でも初期値と一致しなければ保持される。また、checksum不正のRoland DT1は初期値比較を行わず除外される一方、Roland以外や未登録model/addressは保持される。

### 27.5 Glosaとの比較・調査範囲

Glosa READMEのPort Map設定には、Reset対象にチェックされた出力ポートへ、曲開始前に出力機器のReset（GS Reset、XG System On等）を送る機能が記載されている。これは出力先機器の初期化であり、CM6/MTD/GSD/GSD2ファイルを解析して大量のDT1を生成する機能とは別。

今回確認したGlosa `RcpConverter.cs` のRCP/G36変換経路には、CM6/MTD/GSD/GSD2のファイル読込、これらの変換器、機種初期値テーブルを使ったSysEx最適化は見当たらない。GitHubのコード検索でもこれらの識別子に一致する結果は得られなかった。ただしコード検索はインデックス範囲に制約があり得るため、検索結果なしだけでリポジトリ全体に実装が存在しないとは断定しない。

### 27.6 確度・未解決事項

- **確認済み（upstream source）:** MTD/CM6のファイルsignature・最小長・領域offset/length・生成SysEx数（MTD 83、CM6 102）。
- **確認済み（upstream source）:** GSD/GSD2共通変換の入力検査、GSパラメータ領域、生成数68、Patch Parameterのnibble化と2 packet分割。
- **確認済み（upstream source）:** DT1のbyte構造とchecksum式。
- **確認済み（upstream source）:** 初期値テーブル比較、checksum不正DT1の除外、未登録model/addressや長さ不一致を除外しない条件。
- **確認済み（Glosa README / RcpConverter）:** Port Mapによる曲開始前Resetの説明と、今回確認したRCP変換経路に外部制御ファイル展開がないこと。
- **静的導出:** SysEx件数はコード上のpushとloop回数から数えたもの。実ファイルをconverterに入力して取得した実行結果ではない。
- **未確認:** CM6/MTD/GSD/GSD2の実ファイルを使った変換出力と実機再生。特にファイルの機種差・バージョン差に対する互換性。
- **未確認:** Glosaの他コンポーネントに外部制御ファイルを扱う独立実装が存在するか。READMEとRcpConverter、GitHubコード検索の範囲では確認できていない。
- **未確認:** 初期値テーブルが対象とする「SC-55 after GS reset」以外のGS機器・バージョンで、同じ省略判定が安全か。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- upstream `rcm_ctrl_converter.js`（固定commit）— `convertMtdToSysEx`、`convertCm6ToSysEx`、`convertGsdToSysEx`、`makeSysEx`、`checkSum`、`initialValues`、`isSysExRedundant`
- upstream `rcm_converter.js`（固定commit）— GSD/GSD2/CM6/MTD読み込みと制御SysEx最適化の呼び出し
- Glosa `README.md` — Port MapのReset機能
- Glosa `src/Glosa.Core/Rcp/RcpConverter.cs` — RCP/G36変換経路


## 28. 初期値フィルターの比較範囲・sentinel・境界条件（2026-12-17）

### 28.1 初期値テーブルの3種類の値

`isSysExRedundant` は、テーブル値をすべて通常の初期値として扱っているわけではない。コード上、次の意味がある。

- **0..127:** SysEx payload byteと完全一致する必要がある通常の初期値。
- **-1:** 比較対象外（don't care）。条件式 `values[i] >= 0` がfalseになるため、その位置のpayload値は問わない。
- **0x80:** 比較対象外ではなく、通常の7-bit SysEx data byteでは一致しないようにするsentinel。コメントも「0x80 never matches data bytes」と説明している。したがって、この位置を含むpayloadは通常の有効な7-bitデータなら一致判定を通らず、SysExは省略されない。

この違いは重要。MT-32/CM-64のTimbre Memory（model 0x16 / addressH 0x08）の先頭10 byteは `-1` で、任意値を許容する。一方GS System Parameter（model 0x42 / addressH 0x40）の未確認領域は `0x80` で埋められ、該当範囲を含むメッセージを初期値一致として除外しない。

### 28.2 ページごとの比較と境界

照合はmodel ID → addressH → `index=(addrM<<7)|addrL` の順に行う。addressHごとに独立した配列を使い、配列内の `slice(index,index+payload.length)` とpayload長が一致しなければfalse（保持）になる。

このため:
- 未登録model IDは保持。
- 未登録addressHは保持。
- 登録済みでもindexが配列末尾を越えて、取得値がpayload長より短くなれば保持。
- ページ末尾を越えたpayloadを、次のaddressHページへまたいで照合する処理はない。短いsliceとなるため保持される。
- 登録済みpageが空配列の場合も、通常payload長とは一致しないため保持される。

具体例としてMT-32/CM-64 System Area（model 0x16 / addressH 0x10）は、テーブルが空配列で「初期値がないので常に送る」とコメントされている。GS Drum Map Parameter（model 0x42 / addressH 0x49）も空配列で、別のDrum Setを持つ可能性があるため省略しないとコメントされている。

### 28.3 フィルターが省略できる範囲

- MT-32/CM-64 Patch Temporary Area（0x16/0x03）はPart設定とRhythm Setupの初期値を保持する。
- MT-32/CM-64 Patch Memory（0x16/0x05）は128 Patch分の初期値パターンを生成している。
- MT-32/CM-64 Timbre Memory（0x16/0x08）は64 Timbre分の比較配列を生成するが、各Timbreの先頭10 byteはwildcard（-1）。それ以外は0で埋める。
- MT-32/CM-64 System Area（0x16/0x10）は初期値を持たず、常に送信。
- GS System Parameter（0x42/0x40）は既知範囲を比較し、未確認領域を0x80 sentinelで保護する。
- GS Patch Part Parameter（0x42/0x48）は先頭0x90 address分を0x80 sentinelとし、その後に16 Part分のSC-55 after GS reset初期値をnibble化して保持。
- GS Drum Map Parameter（0x42/0x49）は常に送信。

したがって、upstreamはすべてのRoland DT1を削るわけではない。初期値が明示的に定義され、かつpayload全体がその初期値（またはwildcard位置）と一致する範囲に限って省略する。

### 28.4 malformed SysExに対する注意

関数冒頭ではF0/F7と最小長を検査し、Roland DT1のmanufacturer/device/commandとaddress byteを検査する。ただしpayload byteすべてが7-bit（0x00..0x7F）であることを明示的には検証していない。

そのため、GSテーブルの0x80 sentinelは「有効なSysEx data byteは7-bit」という前提のもとで一致しない設計。もし不正なpayload byte 0x80が与えられ、その位置のテーブル値も0x80なら、比較式上は一致し得る。通常のCM6/MTD/GSD変換でこのようなbyteが生成されるかは、ファイル形式の入力制約を含め別途確認が必要。現時点では実データで発生する不具合とは断定しない。

またchecksum不正判定は初期値比較より前に実行されるため、payloadが初期値と一致していてもchecksumが不正ならtrue（redundant）となり除外される。逆に、checksumが正しくても未登録領域や長さ不一致なら保持される。

### 28.5 Glosaへの含意

Glosaで同等の最適化を実装する場合、単にRoland DT1をchecksum検査して初期値と比較するだけではupstream互換にならない。少なくとも次を区別する必要がある。

1. 通常の初期値byte（完全一致必須）。
2. wildcard（MT-32 Timbre Memoryの `-1` 相当）。
3. 常に送信する領域（空ページ）。
4. 比較不能・未登録・ページ境界外（保守的に保持）。
5. 不正checksum（upstreamは除外）。
6. 有効SysExの7-bit制約と、sentinel値の安全性。

ただし初期値テーブルの機種適用範囲はSC-55 after GS resetやMT-32/CM-64の想定状態に依存する。異なるGS機器・互換機・電源投入直後の状態に対し同じ省略判定が正しいかは、実機・仕様資料で検証が必要。

### 28.6 確度・未解決事項

- **確認済み（upstream source）:** `-1` は比較対象外、`0x80` は通常の7-bit data byteと一致させないsentinel。
- **確認済み（upstream source）:** addressHごとの配列で照合し、payload長が一致しない場合は保持。別pageへまたぐ比較はしない。
- **確認済み（upstream source）:** MT-32/CM-64 System AreaとGS Drum Map Parameterは空テーブルで常に送信。
- **確認済み（upstream source）:** MT-32/CM-64 Timbre Memoryは先頭10 byteをwildcardにする。
- **確認済み（upstream source）:** GS Patch Part Parameterは先頭0x90 address分をsentinelとし、その後に16 Part分の初期値を持つ。
- **静的導出:** sentinel 0x80は有効な7-bit payloadには一致しないが、payloadの7-bit検証自体は関数内にない。
- **未確認:** CM6/MTD/GSD/GSD2の実ファイルが常に7-bit payloadを生成するか。フォーマット仕様とサンプルファイルで検証が必要。
- **未確認:** SC-55以外のGS機器、互換機、GS Reset後以外の状態に対する初期値テーブルの妥当性。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- upstream `rcm_ctrl_converter.js`（固定commit）— `initialValues`、`initialGsPartBytes`、`isSysExRedundant`


## 29. 制御ファイル入力検証と7-bitデータ制約（2026-12-17）

### 29.1 CM6 / MTDの入力検証

`convertMtdToSysEx` と `convertCm6ToSysEx` は共通関数から生成され、入力時に次を検査する。

- bufferが存在し、空でない。
- ファイル長がMTD `0x4FE0`、CM6 `0x5843` 以上。
- offset `0x0000..0x000C` が `COME ON MUSIC` で始まる。
- offset `0x0010..0x0011` が `R ` で始まる。
- offset `0x0012..0x0019` が `MT-32` または `CM-64` で始まる。

この検査はヘッダー識別と最低サイズの確認であり、各データ領域のbyte値、領域間の整合性、checksum等を検証するものではない。必要サイズより長い末尾データも許容する。

変換時、System Area、Timbre Memory、Rhythm Setup、Patch Temporary、Timbre Temporary、Patch Memory等の大半は `buf.slice(...)` の値をそのまま `makeSysEx` に渡す。データbyteを7-bitへmaskする処理や、領域全体の7-bit検査は見当たらない。したがって、入力ファイルのデータ領域に0x80以上の値があれば、その値はDT1 payloadにそのまま入り得る（checksumもその値を含めて計算される）。

### 29.2 GSD / GSD2の入力検証と加工

`convertGsdToSysEx` は次を検査する。

- bufferが存在し、空でない。
- 長さが `0x0A71` 以上。
- offset `0x0000..0x000C` が `COME ON MUSIC` で始まる。
- offset `0x000E..0x001B` が `GS CONTROL 1.0` で始まる。

ここでもヘッダーと最低長の検査であり、データ領域全体の7-bit検査はない。

変換時の加工は領域により異なる。
- Master Tune、Master Volume/Key Shift/Panpot、Reverb、Chorus、Voice Reserveは元bufferのbyteを直接取り出してSysEx payloadに入れる。
- Patch Parameterは一部fieldをbit maskし、Rx switch等をbit抽出し、元byteの上位/下位nibbleへ分解する。生成nibbleは0..15に制限されることを `console.assert` で確認する。
- Drum Setup Parameterはlevel/pan/reverb/chorus値を並べ替え、nibble化するため、生成値は0..15になる。
- `makeSysEx` 自体はpayloadの7-bit範囲を検証しない。address値の検査も `console.assert` であり、通常の実行を停止する入力例外処理ではない。

従ってGSDではPatch/Drumのnibble化された領域は7-bit範囲内になる一方、直接コピーされるMaster/Reverb/Chorus/Voice Reserve等の値は、入力値次第で0x80以上を含み得る。ファイル形式上それらの値が常に7-bitであるかは、別途仕様・実ファイル確認が必要。

### 29.3 DT1生成とchecksumの実際

`makeSysEx` は `F0 41 10 model 12 addrH addrM addrL data... checksum F7` を構築する。checksumはaddressとpayloadを合計して7-bit moduloで計算する。

重要なのは、checksum計算の `sum & 0x7F` は合計値を7-bit化するだけで、payload byte自体を7-bitへ変換するものではないこと。payloadに0x80以上があっても、そのbyteはSysEx配列に残る。

addressの範囲検査は `console.assert` のみで、payloadには同等のassertすらない。SysEx総byte数の上限も `console.assert` で確認するだけで、変換関数は検査失敗時にnullを返したり例外を投げたりする明示的処理をしていない。

### 29.4 Section 28の0x80 sentinelとの関係

Section 28で確認した通り、`isSysExRedundant` はpayload byteを7-bit検証せずに初期値と比較する。GS初期値テーブルの `0x80` sentinelは有効な7-bit payloadと一致しない設計だが、変換器もフィルターもpayloadの7-bit制約を実行時に保証していない。

したがって、制御ファイルの該当領域に0x80が存在し、DT1として生成された場合、初期値テーブルのsentinel 0x80と一致する可能性がコード上はある。checksumも同じpayloadを含めて計算されるため、checksum検査を通過する場合がある。これは静的コード上の可能性であり、正式なCM6/MTD/GSD仕様に反するデータが実際に存在することや、通常ファイルで発生することを示すものではない。

### 29.5 確度・未解決事項

- **確認済み（upstream source）:** CM6/MTD/GSDの入力検証はheader signatureとminimum lengthが中心で、データ領域全体の7-bit検査はない。
- **確認済み（upstream source）:** CM6/MTDの多数領域は元byteを直接payloadへコピーする。
- **確認済み（upstream source）:** GSDの直接コピー領域とnibble化領域が混在する。Patch/Drum nibbleは0..15へ加工される。
- **確認済み（upstream source）:** `makeSysEx` はpayload byteをmask/validateせず、checksum計算もpayload自体を7-bit化しない。
- **静的導出:** 0x80以上の元byteが直接コピー領域に存在すればDT1 payloadに残り得る。フィルターの0x80 sentinelと一致する可能性もコード上はある。
- **未確認:** CM6/MTD/GSDファイル形式の正式仕様で、直接コピーされる全領域が0..127に制限されているか。
- **未確認:** 実際の制御ファイルサンプルに0x80以上のbyteが含まれるか、またその位置がDT1 data領域に対応するか。
- **未確認:** 実機・MIDIインターフェースが7-bit外byteを含むSysExをどう扱うか。通常のMIDI SysEx仕様ではdata byteは7-bitだが、ここでは実機挙動を検証していない。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- upstream `rcm_ctrl_converter.js`（固定commit）— `convertMtdToSysEx`、`convertCm6ToSysEx`、`convertGsdToSysEx`、`makeSysEx`、`checkSum`、`isSysExRedundant`


## 30. 別実装によるCM6/GSD検証と7-bit制約の照合（2026-12-17）

### 30.1 比較対象と位置付け

upstreamとは別の公開実装として、ValleyBell/MidiConverters の `rcp2mid.c` を確認した。これは独立した変換実装であり、公式ファイル形式仕様そのものではない。したがって、upstreamとの一致は実装上の相互裏付けとして扱い、正式仕様の証明とは区別する。

参照ファイル: https://github.com/ValleyBell/MidiConverters/blob/master/rcp2mid.c

### 30.2 CM6

別実装の `GetFileVer` は、ファイル先頭の識別文字列とCM6識別位置を確認してfileVer `0x10` と判定する。`ParseCM6File` はさらにfileVerが `0x10` であること、ファイル長が `0x5849` 以上であることを検査する。その後は各領域へのポインタを設定するだけで、LA/PCMデータ領域の全byteを走査して7-bit範囲を検証する処理は見当たらない。

同実装のCM6変換では、System、Patch Temporary、Rhythm Setup、Timbre Temporary、Patch Memory、Timbre Memory、およびPCM領域をRoland SysEx出力へ渡す。ここでもデータ領域の全byteに対する7-bit検証は確認できない。

upstreamとのサイズ差に注意:
- upstream `convertCm6ToSysEx`: 最低 `0x5843` bytes。
- ValleyBell `ParseCM6File`: 最低 `0x5849` bytes。

ValleyBell実装はPCM Channel Volume領域（offset `0x5843`）へのポインタも保持するが、upstream側の変換対象には同領域が含まれていない。従って、この6-byte差は実装間の受理条件差として記録する。どちらが正式仕様に忠実かは、仕様書未確認のため未確定。

なお、ValleyBell側で確認したのはCM6であり、MTD形式の独立検証にはならない。

### 30.3 GSD

別実装の `ParseGSDFile` はfileVer `0x11` と最低長 `0x0A71` を検査し、System/Reverb/Chorus/Part/Drum各領域へのポインタを設定する。領域内byteの7-bit検証は見当たらない。

`Gsd2MidTrk` では、
- System、Reverb、Chorusの値をSysEx出力へ直接渡す。
- Voice ReserveはPart Parameter領域から抽出して直接SysEx出力へ渡す。
- Part Parameterはfield単位のbit抽出・再構成を行う。
- Drum Setupは値を並べ替えた後、`Bytes2NibblesHL` で上位/下位nibbleへ変換する。

`Bytes2NibblesHL` は各byteを `(byte >> 4) & 0x0F` と `byte & 0x0F` に分けるため、その出力は必ず0..15となる。一方、直接渡すSystem/Reverb/Chorus/Voice Reserve値は、入力byteを7-bitへ制限する処理を経ない。

これはSection 29で確認したupstreamのGSD処理と概ね一致する。特に「直接コピー領域」と「nibble化領域」が分かれる点は別実装でも確認できた。

### 30.4 7-bit制約に関する結論の更新

- **実装間で相互確認:** CM6/GSDの主要データ領域について、少なくとも2つの公開変換実装で全byteの7-bit検証は見つからない。
- **実装間で相互確認:** GSDの一部領域は直接コピーされ、Part/Drum系の一部はbit抽出またはnibble化される。
- **静的導出:** 直接コピー領域に0x80以上のbyteが含まれる入力を受け付けた場合、7-bit外の値がSysEx出力へ到達し得る。
- **未確認:** 正式なCM6/MTD/GSD仕様が直接コピー領域を0..127に制限しているか。
- **未確認:** 実際の正規ファイルで7-bit外の値が存在するか。
- **未確認:** ValleyBell実装とupstreamのファイル長差が、仕様上の必須末尾領域の扱いによるものか、実装上の差か。
- **未確認:** MTDについて、別実装で同等の検証を行える公開コードまたは仕様資料。

### 30.5 作業範囲

- 調査Markdownのみ更新。
- 製品コード・テストコード変更なし。
- テスト実行なし。


## 31. CM6 / MTD / GSDの領域境界と最低ファイル長（2026-12-17）

### 31.1 MTDの領域境界（upstream converterの静的計算）

upstream `rcm_ctrl_converter.js` のMTD定義・slice範囲から、次の境界を確認した。endはexclusive。

| 領域 | 開始 | 長さ | 終了 |
|---|---:|---:|---:|
| System Area | 0x0080 | 0x0017 | 0x0097 |
| Patch Temporary | 0x00A0 | 0x0090 | 0x0130 |
| Rhythm Setup Temporary | 0x0130 | 0x0100 | 0x0230 |
| Timbre Temporary (8×0xF6) | 0x0230 | 0x07B0 | 0x09E0 |
| Patch Memory (8×0x80) | 0x09E0 | 0x0400 | 0x0DE0 |
| UserPatch（定義のみ・変換未使用） | 0x0DE0 | 不明 | 不明 |
| Timbre Memory (64×0xF6、stride 0x100) | 0x0FE0 | 最終slice終端 0x4FD6 | 0x4FD6 |

MTD最低長は `0x4FE0`。最後に実際にsliceされる範囲の終端 `0x4FD6` から最低長まで `0x0A` bytes残る。UserPatchはoffset `0x0DE0` として定義されているが、変換処理で参照されない。0x0DE0..0x0FDFがどのような正式領域・予約領域なのかは、ソースだけでは確定できない。

### 31.2 CM6の領域境界

| 領域 | 開始 | 長さ | 終了 |
|---|---:|---:|---:|
| LA System | 0x0080 | 0x0017 | 0x0097 |
| Patch Temporary | 0x00A0 | 0x0090 | 0x0130 |
| Rhythm Setup Temporary | 0x0130 | 0x0100 | 0x0230 |
| Rhythm Setup Temporary 2 | 0x0230 | 0x0054 | 0x0284 |
| Timbre Temporary (8×0xF6) | 0x0284 | 0x07B0 | 0x0A34 |
| Patch Memory | 0x0A34 | 0x0400 | 0x0E34 |
| Timbre Memory (64×0xF6、stride 0x100) | 0x0E34 | 最終slice終端 0x4E2A | 0x4E2A |
| PCM Patch Temporary | 0x4E34 | 0x007E | 0x4EB2 |
| PCM Patch Memory (16×0x98) | 0x4EB2 | 0x0980 | 0x5832 |
| PCM System | 0x5832 | 0x0011 | 0x5843 |

upstreamのCM6最低長は `0x5843` であり、PCM System領域の終端と一致する。従って、upstreamが要求する最低長は、upstream自身が実際にsliceする最後の領域までをちょうど含む。

別実装ValleyBell/MidiConvertersの `ParseCM6File` は最低長 `0x5849` を要求し、offset `0x5843` にPCM Channel Volumeへのポインタも設定する。これは6-byte領域 `0x5843..0x5848` を追加で受理条件に含める差と整合する。upstreamはこの領域を参照しない。

この差から分かるのは実装間の受理条件と利用領域の差までであり、0x5843..0x5848が正式仕様上必須か、予約領域か、別実装が必要以上に長さを要求しているかは未確定。

### 31.3 GSDの領域境界

| 領域 | 開始 | 長さ/stride | 最終終端 |
|---|---:|---:|---:|
| System Parameters | 0x0020 | 4 | 0x0024 |
| Master Volume/Key Shift/Pan | 0x0024 | 3 | 0x0027 |
| Reverb Parameters | 0x0027 | 7 | 0x002E |
| Chorus Parameters | 0x002E | 8 | 0x0036 |
| Part Parameters | 0x0036 | 16×0x7A | 0x07D6 |
| Drum Setup 1 data slice | 0x07D6 | 0x0148 | 0x091E |
| Drum Setup 2 data slice | 0x0922 | 0x0148 | 0x0A6A |
| Master Tune pointer | 0x0A6E | 3 | 0x0A71 |

Drum Setupはstride `0x14C` で配置されるが、変換器が各setupからsliceするのは `0x148` bytesである。各stride末尾の4 bytesはこのsliceに含まれない。2つ目のslice終端 `0x0A6A` からMaster Tune開始 `0x0A6E` までにも4-byte gapがある。

upstreamの最低長 `0x0A71` はMaster Tune 3 bytesの終端と一致する。ただし、upstreamはMaster Tuneを参照せず、コメントで未実装としている。別実装もMaster Tuneへのポインタを保持するが、SysEx送信処理はコメントアウトされている。最低長は、実際に変換出力へ使う最後のbyteより3-byte領域分だけ先まで要求している。

### 31.4 7-bit調査との関係

- CM6/MTDのslice境界は、各領域サイズと最低長の関係を説明するが、値域（0..127）の保証にはならない。
- GSDのPart/Drum変換でnibble化される値域は0..15になる。一方、System/Reverb/Chorus/Voice Reserveなどの直接コピー領域は値域検証がない。
- GSDのMaster Tuneは最低長に含まれるが、変換には使われない。従って最低長チェックが成功しても、未使用領域のbyte値が妥当であることは保証しない。
- CM6の別実装にあるPCM Channel Volume領域は、upstreamの最低長・出力対象外。これが7-bit制約の結論を変える証拠はない。

### 31.5 確度・未解決事項

- **確認済み（upstream source）:** MTD/CM6/GSDの主要領域開始位置・slice長・最低長。
- **確認済み（別実装 source）:** CM6は最低長 `0x5849` とPCM Channel Volume offset `0x5843` を追加で扱う。GSDは最低長 `0x0A71`、Master Tune offset `0x0A6E` を保持する。
- **静的導出:** CM6 upstream最低長はupstreamがsliceするPCM System終端と一致。GSD最低長は未使用Master Tuneの終端と一致。MTDは最後のslice終端後に10 bytes余る。
- **未確認:** MTD UserPatch領域および各gap/reserved領域の正式な意味。
- **未確認:** CM6 PCM Channel Volume 6 bytesの正式な仕様上の必須性。
- **未確認:** GSD Drum Setup各stride末尾4 bytes、2つ目のDrum Setup後からMaster Tuneまでの4 bytesの意味。
- **未確認:** 公式ファイル形式資料による領域定義・各fieldの許容値。
- **未実施:** 製品コード・テストコード変更、テスト実行。

参照:
- upstream `rcm_ctrl_converter.js`（固定commit `e7970973908ae2e49a64754a61fb1c395279f586`）
- ValleyBell/MidiConverters `rcp2mid.c`（別実装。公式仕様ではない）


## 32. CM6 / GSDの歴史資料・公式SysEx資料との照合（2026-12-17）

### 32.1 調査目的と資料の位置付け

Section 31までに残った、CM6/MTD/GSDの予約領域・gap・最低長・値域の正式な意味を確認するため、1990年代のSTed関連資料、独立した現行実装の説明、Roland公式CM-64 Owner's Manualを確認した。

今回確認できた資料は、ファイルの用途・ソフトウェア間の互換性・音源側SysEx転送方式を補強するものだった。一方、CM6/MTD/GSDの全byte offset、各fieldの定義、予約byteの意味を列挙した正式なファイル形式仕様書は確認できていない。音源側のSysEx仕様と、Recomposer側の保存ファイル仕様は別物として扱う。

### 32.2 1996年のSTed v2.07資料

GitHub上で公開されているSTed v2.07mのSTED2.DOCは、文書内に1996-11-17の日付を持つ。記載内容から次を確認できる。

- STed v2.07はRecomposer/98 v2.5FのRCP formatとの互換を掲げる。
- 使用拡張子として .CM6 を「CM-64コントロールデータ」、.GSD を「SC-55コントロールデータ」と分類している。
- 関連ツール一覧には、MCP/MTDからRCM-PC98 v2.0/STed v2.0のRCP/CM6へ変換するMtoR220が記載されている。
- CM6のPCM BANK番号を変換する cm6cv030 が記載され、MT-32で作成したユーザートーンをCM-64/CM-32Lで鳴らすため、PCM BANK No.2をNo.1へ変換する用途と説明されている。
- CM6の音色一覧を出力するtone dumperや、CM-64/CM-32L/MT-32対応のTimbre Editorも関連ツールとして挙げられている。

この資料は、CM6が単なるRCP内蔵SysEx列ではなく、LA/PCM音源のコントロールデータやユーザートーンを扱うファイルとして運用されていたことを補強する。また、MTDとCM6の間に変換ツールが存在したことも確認できる。ただし、MtoR220の説明だけでは変換の内部仕様やMTD/CM6のbyte layoutまでは分からない。

資料:
https://github.com/cat2151/STed2.07m/blob/master/STED207/STED2.DOC

該当箇所は同文書の拡張子一覧（.CM6/.GSD）、関連ツール一覧（MtoR220、tone160、cm6cv030）。

### 32.3 Roland公式CM-64 Owner's Manualで確認できる範囲

Roland公式CM-64 Owner's ManualのMIDI Implementation部分では、Roland Exclusiveのaddress-mapped transferとDT1（Data Set 1、Command ID 12H）が説明されている。

- DT1は、Roland manufacturer ID、Device ID、Model ID、Command ID 12H、address、data、checksum、EOXからなる。
- address mappingは、音源内部のwaveform/tone data、switch status、parameter等を機種依存address spaceに対応付ける方式として説明されている。
- 送信データはaddressに対応する順序で扱われ、機種によって一回のtransactionで扱える長さや分割単位に制限がある。
- 長いSysExではmessage間に時間間隔を設けるone-way transferや、handshake transferが説明されている。

これはupstreamが生成するRoland DT1 SysExの構造・address単位の転送という考え方を、音源メーカーの資料側から裏付ける。ただし、このマニュアルはCM-64のMIDI/SysEx通信仕様であり、Recomposerの .CM6 / .MTD / .GSD ファイル内部のoffset表ではない。従って、DT1のaddressとCM6ファイルoffsetが直接同じ値・同じ配置であるとは推定しない。

資料:
https://cdn.roland.com/assets/media/pdf/CM-64_OM.pdf

該当箇所: Section 2.2 Address-mapped Data Transfer、DT1 (12H)の説明（印刷ページ21–22付近）。

### 32.4 現行の独立資料による用途の再確認

別の公開プロジェクト rcp2mid-web-public の説明では、.cm6 はMT-32/CM-64用、.gsd はSC-55用の音源設定として分類され、RCPと一緒に読み込むとRCP headerに記録されたファイル名で照合し、曲の先頭へ初期化SysExとして挿入すると説明されている。単体ファイルからMIDI/SysExを書き出す機能も説明されている。

MDPlayerのREADMEも、Recomposer（.RCP）の追加参照ファイルとして .CM6 / .GSD を挙げ、LA/GSの音源種設定と関連付けている。

これらは現行の利用実態・互換実装に関する二次資料であり、公式仕様ではない。ただし、Section 26–27でupstreamから確認した「RCPヘッダー参照の外部control fileを読み込み、音源初期化用SysExへ変換する」という設計と整合する。

資料:
- https://github.com/ruliciamisaki/rcp2mid-web-public
- https://github.com/kuma4649/MDPlayer

### 32.5 仕様調査の結論

- **確認済み（1996年のSTed資料）:** .CM6 はCM-64 control data、.GSD はSC-55 control dataとして扱われ、STed/Recomposer互換環境で使用されていた。
- **確認済み（1996年のSTed資料）:** MTDからRCP/CM6へ変換する関連ツール、CM6のPCM BANK変換ツール、CM6 tone dumperが存在した。
- **確認済み（Roland公式CM-64 manual）:** Roland DT1は機種依存address spaceへdataを転送するSysEx方式であり、address/data/checksumを持つ。
- **確認済み（二次資料）:** CM6/GSDをRCPと同時に読み込み、曲先頭の初期化SysExへ変換する実装が存在する。
- **静的導出:** CM6のPCM BANK差異やLA/PCM領域の存在は、Section 31で確認したCM6のPCM領域が実用途を持つことと整合する。ただし、PCM Channel Volume 6 bytesや各gapの意味までは説明しない。
- **未確認:** CM6/MTD/GSDの全byte offsetとfield定義を記載した公式ファイル形式仕様書。
- **未確認:** MTD UserPatch領域、MTD/CM6のpadding、GSD Drum Setup stride内の4-byte gap、GSD末尾gapの正式な意味。
- **未確認:** CM6 offset 0x5843..0x5848のPCM Channel Volume領域がupstream仕様上必須かどうか。
- **未確認:** 直接コピーされる各control-file fieldの正式な許容byte範囲（0..127か、それ以外を含むか）。
- **未確認:** Rolandの音源内部DT1 addressと、Recomposer control fileのbyte offsetの対応表。両者を同一視できる資料は見つかっていない。

### 32.6 次の調査候補

1. STed関連の旧配布アーカイブ・ツール説明に、CM6/GSDのfield定義やdump仕様が含まれるかを確認する。
2. upstreamとValleyBell実装のCM6 parser差（特にPCM Channel Volume）を、関数全体の処理・送信対象まで照合する。
3. GSDの各stride gapと末尾Master Tuneが、旧ツールや別実装で参照されているかを追加調査する。
4. 正規サンプルの値域検証は、信頼できる公開サンプルの出所と配布条件を確認できた場合に限り、コード変更なしの静的解析対象として検討する。

### 32.7 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 33. STed操作資料と独立実装の未使用ポインタ照合（2026-12-17）

### 33.1 STed v2.07操作マニュアルで確認できたCM6の実用途

1996-11-17付のSTED2.MANの「CM64 CON」節を確認した。これはファイルのバイナリ仕様書ではないが、CM6の保存対象・編集対象を当時のアプリケーション操作から確認できる一次資料である。

- CM6コントロールファイルは、ファイル名が設定され、SAVE CM6 / LOAD CM6を実行した場合に演奏で使用される。
- LA Patch Writeでは、User Tone（1–64）/Rhythm(SE) Tone（1–64）をLA partのpreset tone numberへ割り当てる。
- PCM Patch Writeでは、内蔵音色（1–85）/カード音色（1–128）をPCM partのpreset tone numberへ割り当てる。
- PCM Patch Parameterでは、Reverb switch等に加え、PCM音色のLFO/ENVを調整できる。
- Rhythm Patch Writeでは、Rhythm(SE) Tone/User ToneをRhythm partのkey rangeへ割り当てる。
- Timbre Editorはcontrol file内の音色等を編集する。
- CM6をロード・セーブする専用操作があり、CM-64 control dataの初期化操作もある。

したがって、CM6のPCM Patch Temporary/MemoryやLA Timbre/Patch領域が、単なる変換器の便宜的な領域名ではなく、STedの実際の編集機能に対応することが確認できる。一方、この操作マニュアルだけでは各ファイルoffsetやbyte単位のfield配置は確定できない。

資料:
https://github.com/cat2151/STed2.07m/blob/master/STED207/STED2.MAN

### 33.2 STed変更履歴によるPCM領域の補強

STED2.HISのv2.04→v2.05変更履歴（1994-06-23）には、CM6ファイル未転送状態でCM64CONのPCM PATCHを操作すると、その後CARD音色が発音しなくなるCM-64の問題への対処が記録されている。

これは、当時のSTedがCM6の転送状態とPCM Patch/Card音色の動作を関連付けていたことを示す。Section 31で確認したCM6のPCM Patch領域が実用途を持つという判断を補強する。ただし、変更履歴はファイル内部layoutや問題の技術的原因までは説明しない。

資料:
https://github.com/cat2151/STed2.07m/blob/master/STED207/STED2.HIS

### 33.3 ValleyBell実装のCM6ポインタと実際のSysEx出力の区別

ValleyBell/MidiConvertersのrcp2mid.cを関数全体で再確認した。

ParseCM6Fileは次のポインタを設定する。

- laChnVol = file[0x0097]
- pcmChnVol = file[0x5843]

しかし、Cm62MidTrkが実際にSysEx出力へ渡す領域は以下であり、laChnVolとpcmChnVolは参照されない。

- LA System: file 0x0080, 0x17 bytes
- LA Patch Temporary: 0x00A0, 0x90 bytes
- LA Rhythm Setup: 0x0130, 0x154 bytes（0x0130..0x0283を連続領域として出力）
- LA Timbre Temporary: 0x0284, 0x7B0 bytes
- LA Patch Memory: 0x0A34, 0x400 bytes
- LA Timbre Memory: 0x0E34, 0x4000 bytes
- PCM Patch Temporary: 0x4E34, 0x7E bytes
- PCM Patch Memory: 0x4EB2, 0x980 bytes
- PCM System: 0x5832, 0x11 bytes

ソース内でlaChnVolは構造体宣言とポインタ代入の2箇所、pcmChnVolも同じく2箇所のみ。従って、この実装ではどちらも「位置を認識しているがSysEx生成には使用していない」ポインタである。

**Section 31の補足・解釈修正:**
- ValleyBellの最低長0x5849は、pcmChnVolの先頭0x5843に6 bytesアクセス可能な長さを確保しているように見えるが、その6 bytesを実際のSysExへ送信しているわけではない。
- 0x5843..0x5848がファイル形式上存在する可能性と、変換器がそれを出力するかは別問題である。
- ValleyBell実装が6 bytesの内容を検証・変換・送信することは確認できない。
- 同様に、LA Channel Volume 0x0097もポインタは設定されるが、変換関数では送信されない。
- upstream側の最低長は0x5843でPCM System領域の終端と一致する。ValleyBell側の追加6 bytes要求は、upstreamと別実装の受理条件差である。これだけで正式仕様上の必須性は決められない。

参照:
https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/rcp2mid.c

### 33.4 ValleyBell実装のGSD Master Tuneポインタ

ParseGSDFileはmasterTune = file[0x0A6E]を設定する。しかし、Gsd2MidTrkの末尾では「Recomposer 3.0 doesn't seem to send SysEx for the additional Master Tuning settings」とコメントし、masterTuneの出力処理はコメントアウトされている。

ソース内のmasterTune参照は構造体宣言、ポインタ代入、コメントアウトされた出力行に限られる。従って、Section 31で整理したとおり、最低長0x0A71にMaster Tune 3 bytesは含まれるものの、この独立実装も実際のSysEx出力には使っていない。

これはRecomposer 3.0の挙動に関する実装者コメントであり、Roland GSの一般仕様やGSDファイル仕様としてMaster Tuneが不要だと証明するものではない。

### 33.5 GSD編集機能について確認できた範囲

STED2.MANでは、GS/GM Controllerとして外部GSD editor GE.x v0.60 by TAKA-Pを子プロセス起動する旨が記載されている。STED2.HISにも、1994-09-22にmain menuからGSD editor ge.xを起動できるようにした履歴がある。

今回取得したSTed資料はGE.x本体のマニュアルやソースではないため、GSDの内部レコード構造・Drum Setup gap・Master Tune fieldの意味は確認できない。STedがGSD編集機能を外部ツールに委ねていたことまでを確認事実とする。

### 33.6 確度・未解決事項

- **確認済み（STed v2.07操作マニュアル）:** CM6はLA User Tone/Rhythm Tone/PCM Patch/PCM LFO・ENV等を扱うcontrol fileで、LOAD/SAVE後に演奏時のcontrol dataとして使用される。
- **確認済み（STed変更履歴）:** CM6未転送時のPCM PATCH操作とCARD音色の問題が当時の変更履歴に記録されている。
- **確認済み（ValleyBell source）:** LA Channel Volume、PCM Channel Volume、GSD Master Tuneの各ポインタは定義されるが、確認した変換関数のSysEx出力では使用されない。
- **確認済み（ValleyBell source）:** CM6のPCM Channel Volume 6 bytesは最低長に含まれるが、SysEx送信対象ではない。
- **静的導出:** ValleyBellのCM6最低長0x5849はPCM Channel Volume pointer位置0x5843 + 6 bytesに対応する。ただし、6 bytesの値を読み出す処理がないため、最低長要求の意図は推定に留まる。
- **確認済み（STed資料）:** GSD編集は外部GE.x editorを起動する設計だった。
- **未確認:** CM6 LA/PCM Channel Volume領域の正式な意味、保存形式上の必須性、送信しない理由。
- **未確認:** GSD Master Tune fieldの正式な仕様上の意味・必須性。
- **未確認:** GSD Drum Setup stride gapの意味。GE.x本体資料は未確認。
- **未確認:** CM6/MTD/GSDの全offset/fieldを網羅する公式ファイル仕様。
- **未実施:** 製品コード・テストコード変更、テスト実行。

### 33.7 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 34. GSD Drum Setup stride・gap・追加Tuning領域の照合（2026-12-17）

### 34.1 Drum Setup領域の正確な配置

upstreamの `convertGsdToSysEx` とValleyBellの `Gsd2MidTrk` を照合した。両実装は2つのDrum Setupについて同じ開始位置・stride・データ長を使用している。

| Setup | 開始位置 | 読み出し長 | 排他的終端 | 次のstride開始 |
|---|---:|---:|---:|---:|
| Drum Setup 0 | 0x07D6 | 0x148 | 0x091E | 0x0922 |
| Drum Setup 1 | 0x0922 | 0x148 | 0x0A6A | 0x0A6E |

- strideは0x14C bytes。
- 読み出し長は0x148 bytes。
- 各strideの末尾に4 bytesの未使用gapがある。
- 1つ目のgapは0x091E..0x0921、2つ目は0x0A6A..0x0A6D。
- 2つ目のgap直後、0x0A6Eに追加Master Fine/Course Tuning領域が置かれる。

両実装ともDrum Setupデータを `0x148` bytesだけ読み、strideを `0x14C` で進める。このため、上記gapの4 bytesはSysEx生成の入力に含まれない。これは両実装のコードから直接確認できる事実であり、gapが正式仕様上reservedであるか、将来拡張用か、単なるalignment/paddingかは未確認。

### 34.2 Drum Setupのレコード配置

1 Setupの0x148 bytesは、82音 × 4 parameters = 328 bytes（0x148）で完全に一致する。

各音の4 bytesは次の順序で格納される。

1. Drum Level
2. Panpot
3. Reverb Send
4. Chorus Send

ソース上の対応:

- upstream: `bytes.reduce((p, c, i) => p[i % 4][27 + Math.trunc(i / 4)] = c)`
- ValleyBell: `drmPtr[curNote * 4 + curParam]`

いずれも音番号ごとに4 parametersをinterleaveした配列として読む。82音分の値は出力用128-byte parameter bufferのindex 27..108へ格納される。index 0..26および109..127は0で初期化される。

両実装は4 parametersそれぞれについて、82音分の128-byte bufferを作成し、前半64音・後半64音に分割してnibble化し、GS Drum Setup ParameterのSysExへ変換する。したがって、1 Setupあたり4 parameters × 2 halves = 8 SysEx、2 Setup合計16 SysExとなる。

### 34.3 upstreamとValleyBellの変換一致点

- Setup数は2。
- Setup 0/1の開始位置は0x07D6 / 0x0922。
- strideは0x14C、実データ長は0x148。
- 82音×4 parametersのinterleave順は一致。
- 出力bufferのnote indexは27から始まる。
- Level/Pan/Reverb/Chorusをそれぞれ128-byteに展開し、64-byteずつに分けてnibble化する。
- 4-byte gapはどちらも読み出さない。
- 追加Tuning領域0x0A6EはどちらもSysEx出力に使用しない。

実装上、GSD Drum Setup領域のgap処理やパラメータ順に差は見つからなかった。

### 34.4 「Master Tune」の名称が指す2つの別領域

GSDには、名称が混同しやすい2つの領域がある。

**A. System領域内のMaster Tune**
- file offset: 0x0020
- length: 4 bytes
- upstreamは `buf.slice(0x0020, 0x0024)` をGS address 40 00 00へ送る。
- ValleyBellは `sysParams = file[0x0020]` として4 bytesを保持し、GS address 40 00 00へ送る。
- これは両実装で実際に出力されるSystem Parameter領域であり、Section 27で数えた68 SysExの先頭1件に該当する。

**B. ファイル末尾の追加Master Fine Tune / Master Course Tuning**
- file offset: 0x0A6E
- length: 3 bytes（最低長0x0A71まで）
- upstreamはこの位置を参照する処理を持たず、出力しない。
- ValleyBellは `masterTune = file[0x0A6E]` を設定するが、`Gsd2MidTrk` 内の出力コードはコメントアウトされている。
- ValleyBellのコメントは、Recomposer 3.0がこの追加Tuning設定用SysExを送信しないように見える、という実装者の観察である。

したがって、Section 31の「Master Tune pointer at 0x0A6E」は、より正確には「追加Master Fine/Course Tuning領域」と呼ぶ。0x0020の4-byte System Master Tuneとは別物である。最低長0x0A71が0x0A6Eの3 bytesまで含むことは確認できるが、ファイル形式上の必須性や値の意味までは確定しない。

### 34.5 追加4-byte gapと最低長の関係

- 2つ目のDrum Setupデータは0x0922から0x0A69まで。
- 0x0A6A..0x0A6Dの4 bytesはDrum Setup stride末尾のgap。
- 0x0A6E..0x0A70の3 bytesはValleyBellが追加Tuning pointerとして認識する領域。
- upstream/ValleyBellのGSD parser最低長0x0A71は、追加Tuning領域の終端までを含む。
- upstreamは追加Tuning領域を出力せず、ValleyBellもpointerを設定するだけで出力しない。

最低長がこの追加領域まで要求する理由は、両実装の処理だけからは説明できない。旧Recomposer/GE.xの保存形式上の制約か、未対応機能の領域確保か、別用途かは未確認。

### 34.6 1996年STed資料との照合限界

STed v2.07資料はGSDをSC-55 control dataとして扱い、GS/GM Control Data Editor GE.x v0.60を関連ツールとして記載する。しかし、今回確認したSTed資料にはGSDのDrum Setup byte layout、4-byte gap、追加Tuning領域の詳細説明はない。

GE.x本体のソースや完全な操作マニュアルは今回確認できていない。従って、gapの意味や追加Tuningの正式仕様をSTed資料で裏付けることはできなかった。

### 34.7 確度・未解決事項

- **確認済み（upstreamとValleyBell）:** Drum Setupは2つ、各データ長0x148、stride 0x14C。
- **確認済み（upstreamとValleyBell）:** 各Setup末尾4 bytesは両実装とも読み出さない。
- **確認済み（upstreamとValleyBell）:** 0x148 bytesは82音×4 parametersで構成され、順序はLevel/Pan/Reverb/Chorus。
- **確認済み（upstreamとValleyBell）:** 出力用bufferのindex 27..108へ82音分を配置し、他は0で埋める。
- **確認済み（upstreamとValleyBell）:** 1 Setupあたり8 SysEx、2 Setup合計16 SysEx。
- **確認済み:** 0x0020..0x0023の4 bytesはSystem Master Tuneとして実際に出力される。
- **確認済み:** 0x0A6E..0x0A70の追加Fine/Course Tuning領域はValleyBellがpointerを設定するが出力しない。upstreamも出力しない。
- **静的導出:** 0x0A6A..0x0A6Dは2つ目のDrum Setup stride末尾4-byte gapであり、追加Tuning領域0x0A6Eの直前に位置する。
- **未確認:** Drum Setup stride末尾gapの正式な意味。
- **未確認:** 0x0A6Eの追加Tuning領域の値定義・必須性・保存目的。
- **未確認:** GE.x本体の実装がgap/追加Tuning領域をどう扱うか。
- **未確認:** GSD全体の公式byte-level format specification。

### 34.8 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。

## 35. GE.xの位置付けと追加Tuning領域に関する公式SC-55資料の照合（2026-12-17）

### 35.1 STed資料で確認できるGE.xの位置付け

STed v2.07のSTED2.DOCとSTED2.MANを再確認した。

- STED2.DOCはge060.Lzhを「GS/GM control Data Editor Version 0.60」、作者TAKA-P、1994/95年として記載する。
- 同資料の説明では、GE.xはRecomposer/98 v2.5xの機能の一つであるGS/GM Controller部をX680x0上で再現・拡張したもの。
- STED2.MANの「SC55 CON」項目では、GE.x v0.60を子プロセスとして起動すること、PATHの通った場所に置くことを説明し、GE.xを「GSDエディタ」と明記する。
- STed2.07mリポジトリのSTED207ディレクトリ一覧にはSTED2.DOC、STED2.MAN、音源定義ファイル等はあるが、ge060.Lzh / GE.x本体は含まれていない。

このため、GE.xがGSD編集用ツールであること、およびRecomposerのGS/GM Controller機能を再現・拡張する目的だったことは資料上確認できる。一方、今回参照できたSTedリポジトリ内にはGE.x本体やその内部実装資料はなく、GSDの各byte offsetや追加Tuning領域の処理をGE.xから直接確認することはできなかった。

### 35.2 Roland公式SC-55資料が示すMaster Fine/Coarse Tune

Roland公式SC-55 Owner's ManualのMIDI Implementationには、SC-55が受信可能なRPNとして以下が記載されている。

- RPN 0 (00 00): Pitch Bend Sensitivity
- RPN 1 (00 01): Master Fine Tuning。Data Entry MSB/LSBを使用。
- RPN 2 (00 02): Master Coarse Tuning。Data Entry MSBを使用。
- RPN Null (7F 7F): RPN/NRPN選択解除。

同資料はRPN MSB/LSBをCC#101/100で指定し、Data Entryで値を送る手順も説明する。従って、Master Fine Tuning / Master Coarse Tuningという機能自体はSC-55の公式MIDI仕様で裏付けられる。

ただし、これはMIDIでのRPN制御仕様であり、RecomposerのGSDファイル内の保存形式を規定するものではない。特に、GSD offset 0x0A6Eの3 bytesがRPN 1の2 bytesとRPN 2の1 byteに対応する可能性は考えられるものの、現時点でそのbyte順・値表現・符号・初期値を示す一次資料は見つかっていない。従って、この対応付けは仮説に留める。

また、Roland公式SC-55 Owner's Manualの本文ではMaster Tune（全体の基準ピッチ）と各PartのFine Tuneを別の操作として説明している。GSD offset 0x0020の4-byte System Parameterと、offset 0x0A6Eの追加Fine/Course Tuning領域を同一視しない方がよい。

### 35.3 upstreamのコメントと公式仕様の関係

upstream rcm_ctrl_converter.jsのGSD変換末尾には、Master Fine Tune / Master Course Tuningについて「universal SysExを追加する必要があるか」とするコメントがあり、実際のSysEx生成処理はない。

ValleyBell版もoffset 0x0A6EをmasterTuneとして保持するが、変換処理では出力コードがコメントアウトされている。コメントはRecomposer 3.0が追加Master Tuning設定のSysExを送信していないように見える、という観察を記載する。

これらは、少なくとも両変換実装が当該3 bytesを通常のGSD→SysEx変換に反映していないことを示す。一方、Roland公式SC-55がRPN 1/2を受信する事実は、当該領域のGSD保存仕様やRecomposerがそれらを送信したかどうかを証明しない。RPNとUniversal SysExは異なるMIDIメッセージ方式であり、upstreamコメントも方式の確定には至っていない。

### 35.4 確度・未解決事項

- **確認済み（STed資料）:** GE.x v0.60はTAKA-P作、1994/95年のGS/GM Control Data Editorとして紹介される。
- **確認済み（STed資料）:** GE.xはRecomposer/98 v2.5xのGS/GM Controller機能をX680x0上で再現・拡張するものと説明される。
- **確認済み（STed資料）:** STedはGE.xをGSDエディタと呼び、子プロセスとして起動する。
- **確認済み（リポジトリ内容）:** STed2.07mの公開STED207ディレクトリにはGE.x本体は含まれていない。
- **確認済み（Roland公式SC-55 MIDI Implementation）:** SC-55はRPN 1 Master Fine TuningとRPN 2 Master Coarse Tuningを受信できる。
- **確認済み（upstream/ValleyBell）:** GSD offset 0x0A6Eの追加Tuning領域は通常の変換SysEx出力に使われていない。
- **仮説:** GSD offset 0x0A6Eの3 bytesがMaster Fine Tune 2 bytes + Master Coarse Tune 1 byteを保持する可能性。ただしbyte順・符号・値形式の根拠は未確認。
- **未確認:** GE.xの実装または完全な操作マニュアルにおける0x0A6E領域の読み書き。
- **未確認:** Recomposer/98が追加Tuning領域をどのMIDIメッセージ方式（RPN、Universal SysEx、その他）で音源へ送っていたか。
- **未確認:** 0x0A6E領域が必須データか、任意データか、互換性のために確保された領域か。

### 35.5 参照資料

- STed v2.07 STED2.DOC: https://github.com/cat2151/STed2.07m/blob/master/STED207/STED2.DOC
- STed v2.07 STED2.MAN: https://github.com/cat2151/STed2.07m/blob/master/STED207/STED2.MAN
- Roland公式SC-55 Owner's Manual（MIDI Implementation）: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland公式SC-55 Owner's Manual（Master Tune操作）: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf

### 35.6 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 36. GSD Drum Setupの4パラメータとRoland公式SC-55資料の照合（2026-12-17）

### 36.1 upstreamがGSDから生成するDrum Setup SysEx

upstream `rcm_ctrl_converter.js` の `convertGsdToSysEx` を再確認した。

- GSDにはDrum Setup領域が2つあり、各領域から82音×4項目（Level / Panpot / Reverb / Chorus）を読み取る。
- 4項目はそれぞれ128要素の配列へ配置され、GSDの82音分は配列index 27..108へ入る。
- 各128要素の配列は先頭64要素・後半64要素に分割し、各値を上位/下位nibbleへ変換して送信する。
- 1 Drum Setupにつき8 SysEx（4項目×2 packet）、2 Drum Setup合計16 SysEx。
- Map 1（i=0）の送信先は次の通り。
  - Level: `49 02 00` / `49 03 00`
  - Panpot: `49 06 00` / `49 07 00`
  - Reverb Depth: `49 08 00` / `49 09 00`
  - Chorus Depth: `49 0A 00` / `49 0B 00`
- Map 2（i=1）は各アドレスのmiddle byteに0x10を加え、`49 12`、`49 16`、`49 18`、`49 1A` を使用する（各2 packet）。

### 36.2 Roland公式SC-55資料とのアドレス照合

Roland公式SC-55 Owner's ManualのDRUM MAP PARAMETER表（PDF p.83）には、128要素のDrum Map bulk dump領域が次のように記載されている。

- `49 00 00`: PLAY KEY NUMBER
- `49 02 00`: LEVEL
- `49 04 00`: ASSIGN GROUP NUMBER
- `49 06 00`: PANPOT
- `49 08 00`: REVERB DEPTH
- `49 0A 00`: CHORUS DEPTH
- `49 0C 00`: Rx. NOTE ON/OFF
- `49 0E 00`: DRUM MAP NAME

同表は各parameter blockのサイズを`00 02 00`（2 packet）としている。これはupstreamが使用するMap 1のアドレスと一致する。Map 2のアドレスはMap 1のmiddle byteに0x10を加えた配置であり、Roland公式資料のMap番号定義（0=MAP1、1=MAP2）とも整合する。

同じ公式マニュアルのDRUM SETUP PARAMETER表（PDF p.82）は、個々のドラム音に対するparameter addressを別形式で示している。

- `41 02 rr`: LEVEL
- `41 04 rr`: PANPOT
- `41 05 rr`: REVERB DEPTH
- `41 06 rr`: CHORUS DEPTH

ここで`rr`はドラムパートのnote number（00H..7FH）。従って、Level/Panpot/Reverb/Chorusという4項目の意味はRoland公式資料で裏付けられ、upstreamの`49 xx 00`は個別parameter addressではなく、128要素分を送るDrum Map bulk dump blockのアドレスと解釈できる。

### 36.3 82音と128音の差、およびゼロ埋め

upstreamは各parameterについて128要素の配列を作成し、GSDの82値をindex 27..108へ配置する。従って出力配列では次の範囲が0のまま残る。

- index 0..26: 27要素
- index 27..108: GSD由来の82要素
- index 109..127: 19要素

Roland公式SC-55資料はDrum Map bulk dumpを128要素（`00 02 00`、2 packet）として規定し、個別parameter表もnote number 0..127を許容する。これはupstreamが128要素の領域を送る理由と整合する。

ただし、公式資料からはGSDの82値がなぜindex 27..108に対応するのか、また残り46要素がGSD形式上の未使用領域なのか、Recomposer側の固定範囲なのかまでは確認できない。ゼロ埋めはupstreamコードの動作として確定するが、その形式上の理由は未確定である。

### 36.4 NRPNとの照合上の注意

Roland公式SC-55 Owner's ManualのMIDI Implementation（PDF p.75）は、ドラム音単位で受信可能なNRPNとして次を掲載している。

- NRPN MSB/LSB `1A 7F`: TVA level of drum instrument
- NRPN `1C rr`: Panpot of drum instrument
- NRPN `1D rr`: Reverb send level of drum instrument

同じNRPN一覧にはChorus Send Levelに相当するドラムNRPN項目が見当たらない。一方、公式のDrum Setup Parameter表およびDrum Map bulk dump表にはChorus Depthが明記されている。

従って、Chorus Depthは公式GS SysExのDrum Setup parameterとして確認できるが、今回参照したSC-55のNRPN一覧から同じ機能のNRPN制御まで確認できたとは言えない。SysExで設定できることとNRPNで設定できることを同一視しない。

### 36.5 GSDから出力されない他のDrum Map項目

Roland公式のDrum Map bulk dump表には、upstreamがGSDから生成する4項目以外にも、PLAY KEY NUMBER、ASSIGN GROUP NUMBER、Rx. NOTE ON/OFF、DRUM MAP NAMEが存在する。

upstreamのGSD変換では、今回確認したGSD Drum Setup領域からこれらの項目を生成していない。これは「SC-55にその機能がない」という意味ではなく、少なくとも当該GSD変換ルーチンがこの領域から出力していないという範囲の事実である。GSD内の別領域に相当値があるか、Recomposer/GE.xが別の経路で設定していたかは未確認。

### 36.6 確度・未解決事項

- **確認済み（upstream）:** GSD Drum Setupの4項目はLevel/Panpot/Reverb/Chorusであり、各82値を128要素配列のindex 27..108へ配置する。
- **確認済み（upstream）:** 128要素配列の残り46要素は0で初期化される。
- **確認済み（Roland公式SC-55資料）:** Drum Map bulk dumpの`49 02`、`49 06`、`49 08`、`49 0A`はそれぞれLevel、Panpot、Reverb Depth、Chorus Depth。
- **確認済み（Roland公式SC-55資料）:** Drum Map bulk dump blockは128要素・2 packetであり、Map 1/Map 2の区別がある。
- **確認済み（Roland公式SC-55資料）:** 個別parameter表では`41 02 rr`、`41 04 rr`、`41 05 rr`、`41 06 rr`が同じ4項目に対応する。
- **確認済み（Roland公式SC-55資料）:** MIDI ImplementationのNRPN一覧にはドラムLevel、Panpot、Reverbが掲載されるが、同一覧にドラムChorus項目は見当たらない。
- **確認済み（upstreamと公式資料の照合）:** upstreamのMap 1 SysExアドレスは公式SC-55 Drum Map bulk dump表と一致する。
- **未確認:** GSDの82値がindex 27..108に置かれる歴史的・形式的理由。
- **未確認:** 0..26および109..127のゼロ埋め領域がGSD仕様上の未使用領域なのか、Recomposerの固定変換仕様なのか。
- **未確認:** GSD内にPLAY KEY NUMBER、ASSIGN GROUP NUMBER、Rx. NOTE ON/OFF、DRUM MAP NAMEに相当する情報が別途存在するか。
- **未確認:** SC-55以外のGS音源で、同じDrum Map bulk dump parameter配置・受信範囲が完全に一致するか。

### 36.7 参照資料

- Roland公式SC-55 Owner's Manual（DRUM MAP PARAMETER bulk dump表、PDF p.83）: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland公式SC-55 Owner's Manual（DRUM SETUP PARAMETER表、PDF p.82）: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland公式SC-55 Owner's Manual（MIDI Implementation / NRPN表、PDF p.75）: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- upstream rcm_ctrl_converter.js（pinned commit e7970973908ae2e49a64754a61fb1c395279f586）: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js

### 36.8 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 37. GSDの82音範囲とSC-55の複数ドラムセット定義の照合（2026-12-17）

### 37.1 問題設定

Section 34/36で確認したupstreamのGSD変換は、各Drum Setupの82値を128要素配列のindex 27..108へ配置する。

`index = 27 + Math.trunc(i / 4)` であり、4 parameterを1音分として読むため、`i=0..327` の範囲はnote index 27..108をカバーする。範囲の要素数は`108 - 27 + 1 = 82`。

今回、この82という値がSC-55のドラムセット群のノート番号範囲と関係するか、Roland公式SC-55 Owner's ManualとSTed v2.07のSC55.DEFを照合した。

### 37.2 Roland公式SC-55ドラムセット表

Roland公式SC-55 Owner's ManualのDrum Set Table（PDF pp.70-71）には、複数のドラムセットとノート番号が記載されている。

- Standard/Jazz等の通常セット群の表はnote 27から始まり、note 87まで続く。
- note 88にはOrchestra SetのApplauseが掲載されている。
- SFX Setはnote 39..84の範囲。
- CM-64/32L Setはnote 34がNo Sound、note 35から音が割り当てられ、note 108まで続く。
- 同マニュアルはCM-64/32L Setについて、MT-32のドラムセットにSFX音を追加したものと説明している。

したがって、SC-55の通常ドラムセット群とCM-64/32L互換セットを合わせると、最小note 27から最大note 108までの範囲をカバーする。SFX Setの範囲もこの中に含まれる。

この全体範囲は`27..108`、ちょうど82個であり、upstreamがGSDから取り出す82値の範囲と一致する。

### 37.3 STed v2.07 SC55.DEFとの照合

STed v2.07の`STED207/SC55.DEF`には、GS drum set一覧が定義されている。定義の`GSds:` header/offsetと各セットの空欄を含む配置は、Roland公式表のノート番号配置と整合する。

- Standard Set: `#part=32 ... GSds:,24`。先頭3位置が空欄で4番目にHigh Qが置かれるため、note 27から始まる。定義データはnote 87までの配置を持つ。
- Orchestra Set: `#part=39 ... GSds:,24`。note 88位置にApplauseが置かれ、公式表のnote 88と一致する。
- SFX Set: `#part=40 ... GSds:,36`。先頭3位置が空欄でHigh Qがnote 39に置かれ、最後のBubbleはnote 84に対応する。
- CM-64/32L Set: `#part=41 ... GSds:,32`。先頭3位置が空欄でAcoustic Bass Drumがnote 35に置かれ、最後のBubbleはnote 108に対応する。

STED2DEF.DOCは`#part`定義にheaderとoffsetを指定する形式を説明しており、SC55.DEF内のoffset値・空欄・並びは公式マニュアルのnote number表と一致する。これはGSDの82値の範囲を、複数ドラムセットで共通に使われるnote番号windowとして読む仮説を補強する。

### 37.4 82音範囲の意味についての評価

**強く支持される解釈:** GSDの82値は、SC-55で扱うドラムセット群のうち、通常セット側のnote 27からCM-64/32L互換セット側のnote 108までを共通範囲として保持する設計である可能性が高い。

この解釈なら、GSD側で全82位置を固定長で保存し、あるセットで使われないnote位置にも値領域を持つことを説明できる。また、upstreamが値を128要素のGS Drum Map bulk dump配列のindex 27..108へ置き、残りを0にする実装とも整合する。

ただし、Rolandの取扱説明書はSC-55のドラムセットとnote番号を示すものであり、GSDファイルの内部レイアウトやRecomposerの設計理由を直接規定する資料ではない。従って、82値と27..108の一致は確認できたが、「Recomposerがこの複数セットの範囲を理由にGSDを82音固定にした」と明記する一次資料は未発見である。

### 37.5 独立したSC-55 bulk dump解析資料との境界差

個人解析資料「Roland SC-55のバルクダンプデータの解析資料」は、ドラム音ごとのパラメータをnote 27..88のoffsetで参照すると説明している。

一方、Roland公式SC-55 Owner's Manualでは通常セット群の表にnote 27..87があり、note 88にはOrchestra Setの音が掲載され、さらにCM-64/32L Setはnote 108まで続く。

これらは必ずしも矛盾しない。個人解析資料の27..88は解析対象SC-55のドラムマップの説明範囲であり、公式マニュアルの全セット（特にCM-64/32L互換セット）を含む最大範囲とは対象が異なる可能性がある。ただし、個人解析資料の「27..88」がどのセット/parameter tableを厳密に指すか、また1 note分の差が生じる理由は未確認として残す。

### 37.6 確度・未解決事項

- **確認済み（upstream）:** GSD Drum Setupの82値はnote index 27..108に配置される。
- **確認済み（Roland公式SC-55資料）:** 通常セット群はnote 27から始まり、note 88にはOrchestra Setの音がある。
- **確認済み（Roland公式SC-55資料）:** SFX Setはnote 39..84、CM-64/32L Setはnote 35..108に音が割り当てられる（note 34はNo Sound）。
- **確認済み（Roland公式SC-55資料）:** CM-64/32L SetはMT-32ドラムセットにSFX音を追加したものと説明される。
- **確認済み（STed SC55.DEF）:** Standard/Orchestra/SFX/CM-64/32L各セットのheader offsetと空欄を含むリスト配置は、公式マニュアルのnote number表に対応する。
- **強く支持される解釈:** GSDの82値は、複数のドラムセットが使うnote 27..108を共通の固定長範囲として扱う設計である可能性が高い。
- **未確認:** GSD/Recomposerの一次資料に、82値をnote 27..108とする理由が明記されているか。
- **未確認:** 個人解析資料のnote 27..88という記載と、公式マニュアルの全ドラムセット範囲との厳密な対象差・1 note差の理由。
- **未確認:** この固定範囲がSC-55以外のGS音源や後継機種でも同じ設計意図で使われるか。

### 37.7 参照資料

- Roland公式SC-55 Owner's Manual（Drum Set Table、PDF pp.70-71）: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- STed v2.07 SC55.DEF: https://github.com/cat2151/STed2.07m/blob/master/STED207/SC55.DEF
- STed v2.07 SC55MK2.DEF: https://github.com/cat2151/STed2.07m/blob/master/STED207/SC55MK2.DEF
- STed v2.07 STED2DEF.DOC: https://github.com/cat2151/STed2.07m/blob/master/STED207/STED2DEF.DOC
- yyagi「Roland SC-55のバルクダンプデータの解析資料」: https://sites.google.com/site/yyagisite/material/sc55bulk
- upstream rcm_ctrl_converter.js（pinned commit e7970973908ae2e49a64754a61fb1c395279f586）: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js

### 37.8 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 38. SC-88Pro公式仕様によるGSD Drum Setupの再照合・Section 36/37の補足（2026-12-17）

### 38.1 調査方針の修正

Section 36/37ではSC-55を中心にGSD Drum Setupの出力先と82音範囲を照合した。しかし、対象は特定機種のSC-55再現ではなく、RCP/GSDからSMFへの変換互換性である。従って、SC-55だけでGS音源全体の仕様を一般化しない。今回、Roland公式SC-88Pro Owner's ManualのMIDI Implementationを追加照合した。

### 38.2 SC-88ProはSC-55互換を含む複数の音色Mapを持つ

SC-88Pro公式Owner's Manual（Introduction、p.6相当）には、SC-88ProがGS対応機であり、SC-55/55mkIIおよびSC-88と同じ音色を含み、それらのsong dataを正しく再生できるようにした旨が記載される。

同マニュアルのMap説明（pp.20-21、112-113）では次を区別する。

- Native Map
- SC-55 Map
- SC-88 Map

SC-55 MapはSC-55/55mkIIと「almost the same sounds」と説明され、SC-88 MapはSC-88の音色構造を再現する。SC-88Pro互換モードでは、Bank Select LSB 0/1/2によりNative/SC-55/SC-88 Mapを選択する説明がある。

従ってSC-88Proは、SC-55互換性と上位機種固有拡張を同じ機器上で比較できる有用な対象である。ただし、SC-55 Mapを選んでも全機能・全挙動がSC-55と同一であるとは、マニュアルは保証していない。

### 38.3 Drum Setup個別パラメータの公式定義

SC-88Pro公式MIDI Implementation（PDF p.199）のDrum Setup Parameters表は、Map番号m（0=MAP1、1=MAP2）とドラムパートのnote number rr（00H..7FH）を定義し、次を明記する。

- `41 m1 rr`: PLAY NOTE NUMBER
- `41 m2 rr`: LEVEL（TVA level、NRPN#26）
- `41 m3 rr`: ASSIGN GROUP NUMBER
- `41 m4 rr`: PANPOT（NRPN#28。ただしRANDOM値は例外）
- `41 m5 rr`: REVERB SEND LEVEL（NRPN#29）
- `41 m6 rr`: CHORUS SEND LEVEL（NRPN#30）
- `41 m7 rr`: Rx. NOTE OFF
- `41 m8 rr`: Rx. NOTE ON
- `41 m9 rr`: DELAY SEND LEVEL（[88]拡張、NRPN#31）

SC-88Proでは、Chorus Send Levelが公式に定義され、NRPN#30（MSB 0x1E）でも設定可能である。Delay Send Levelも[88]拡張として定義され、NRPN#31（MSB 0x1F）に対応する。ただし、同一ドラム音についてChorus SendとDelay Sendを同時に使用できない制約がある。

この結果、Section 36の「SC-55公式マニュアルのNRPN一覧にはドラムChorus項目が見当たらない」という記述は、SC-55資料を調べた結果としては維持できるが、GS全体の一般化には使えない。少なくともSC-88ProではChorus NRPNが明確に存在する。Section 36の機種依存の留保を強化する。

### 38.4 GSD変換が送る49h領域とSC-88ProのBulk Dump範囲

SC-88Pro公式マニュアルのExclusive Address Block Mapでは、Model ID 42hの`41 00 00`をDRUM SETUP A、`51 00 00`をDRUM SETUP Bとする。

同マニュアルのParameter Dump Contents表（PDF p.203相当）では、Bulk Dumpの範囲を次のように記載する。

- `49 00 00 - 49 1F 7F`: DRUM SETUP A
- `59 00 00 - 59 1F 7F`: DRUM SETUP B

upstream GSD converterが出力する`49 02 00`/`49 03 00`（Level）、`49 06 00`/`49 07 00`（Panpot）、`49 08 00`/`49 09 00`（Reverb）、`49 0A 00`/`49 0B 00`（Chorus）は、SC-88ProのDRUM SETUP A bulk-dump address range内に収まる。Map 2用にmiddle byteへ0x10を加えるupstreamの出力も、`49 00..1F`の範囲と整合する。

SC-88Proマニュアルの個別parameter address（41h）とBulk Dump block address（49h）は別のアドレス表である。前者は1音分の個別parameterアクセス、後者はDrum Setup A/BのBulk Dump領域であり、両者を同じアドレス形式と混同しない。

### 38.5 GS互換性と拡張パラメータの扱い

SC-88Pro公式マニュアルのParameter Dump説明（PDF p.203相当）は、同機のParameter Dump dataにはGS format compatible devices向けデータが含まれ、互換機間で双方向互換と説明する。一方で、SC-88Proで新たに拡張されたparameterの設定によっては再生結果が異なる場合があるとも明記する。また、他のGS機器がSC-88ProのBulk Dumpを受け取ると、認識できない拡張parameterに対してAddress Error等を表示する場合があるが、認識可能なparameterは正しく設定されると説明する。

この注意書きは今回の互換性判断に重要である。

- 49h/59h Drum Setup bulk blockの基礎構造をGS互換機間で共有する根拠になる。
- ただし、SC-88Pro固有の追加parameter（例：Delay Send Level）まで全GS機器が対応すると推定してはいけない。
- SC-55とSC-88Proの比較では、共通parameterと[88]/[Pro]拡張を分けて評価する必要がある。

### 38.6 82音範囲についてSection 37の結論を限定

SC-88Proの個別Drum Setup Parameter表は、note number rrを`00H..7FH`（0..127）と定義する。Bulk DumpのDrum Setup領域も128音分のアドレス空間を持つ。

したがって、SC-88Proの仕様から「GS Drum Setup自体がnote 27..108の82音だけを扱う」とは言えない。Section 37で示した27..108（82個）の一致は、SC-55の複数ドラムセット定義とupstream GSD変換の固定範囲との整合性を示すものに限定する。

現時点でより妥当な整理は次の通り。

- GS/SC-88Pro側のDrum Setupパラメータ空間：note 0..127。
- upstream GSD converterがGSDファイルから読み取る範囲：note index 27..108の82値。
- その82値がGSDの歴史的ファイル形式に固定された範囲である理由：未確定。
- 82値の範囲とSC-55/CM-64互換ドラムセット群のnote範囲との一致：観察された整合性であり、設計理由を直接証明するものではない。

### 38.7 Section 36/37からの修正・補足

- Section 36のSC-55 NRPN一覧でChorusが見当たらなかった点はSC-55資料に限定する。SC-88ProではNRPN#30（1E rr）としてDrum Instrument Chorus Send Levelが明記される。
- SC-88ProではDelay Send Level（NRPN#31、1F rr）が追加されるが、[88]拡張であり、SC-55や他GS機器へ一般化しない。
- SC-88ProのDrum Setup individual parameter addressは41h、Bulk Dump address blockは49h/59h。GSD converterの49h出力は後者の範囲と一致する。
- SC-88Proはnote 0..127をparameter addressとして定義するため、82音はGS共通の上限ではなく、GSD入力側の固定範囲として扱う。
- SC-88Proの互換性記述はGS互換性を支持するが、拡張parameterの完全互換性までは保証しない。

### 38.8 確度・未解決事項

- **確認済み（Roland公式SC-88Pro）:** SC-88ProはSC-55 Map、SC-88 Map、Native Mapを持つ。
- **確認済み（Roland公式SC-88Pro）:** Drum Setup個別parameterはnote 0..127を対象にする。
- **確認済み（Roland公式SC-88Pro）:** Level、Panpot、Reverb、ChorusはDrum Setup個別parameterとして定義される。
- **確認済み（Roland公式SC-88Pro）:** Chorus NRPN#30（1E rr）、Delay NRPN#31（1F rr）が存在し、Delayは[88]拡張。
- **確認済み（Roland公式SC-88Pro）:** 49h/59hはDRUM SETUP A/BのBulk Dump範囲である。
- **確認済み（upstreamとSC-88Pro公式資料の照合）:** upstream GSD converterの49h出力アドレスはSC-88Pro DRUM SETUP A Bulk Dump範囲内にある。
- **確認済み（Roland公式SC-88Pro）:** GS互換機間のParameter Dump互換性を説明する一方、新規拡張parameterでは結果差や未認識Address Errorの可能性も説明する。
- **修正した解釈:** GSDの82音をGS/SC-88Pro全体のDrum Setup上限とは扱わない。GSD入力側の固定範囲として扱う。
- **未確認:** SC-55とSC-88ProのSC-55 Map選択時に、GSD由来の全128音分Bulk Dumpがどこまで同一に反映されるか。
- **未確認:** GSDの82音領域（note 27..108）が、Recomposerの形式設計上どの資料・機種を基準に定められたか。
- **未確認:** SC-88ProのDRUM SETUP B（59h）と、upstream GSDの2 Drum Setup（49h内Map1/Map2）の対応関係。GSDの2セットがSC-88ProのA/B blockに対応すると断定しない。
- **未確認:** SC-88Proの[88]拡張Delay Send Levelを、GSDの元データが保持しているか。現行upstream GSD converterの対象4項目には含まれない。

### 38.9 参照資料

- Roland公式SC-88Pro Owner's Manual（MIDI Implementation / Drum Setup Parameters、PDF p.199）: https://static.roland.com/assets/media/pdf/SC-88PRO_OM.pdf
- Roland公式SC-88Pro Owner's Manual（Exclusive Address Block Map、PDF pp.188-189相当）: https://static.roland.com/assets/media/pdf/SC-88PRO_OM.pdf
- Roland公式SC-88Pro Owner's Manual（Parameter Dump Contents、PDF p.203相当）: https://static.roland.com/assets/media/pdf/SC-88PRO_OM.pdf
- Roland公式SC-88Pro Owner's Manual（SC-55/SC-88/Native Map compatibility mode、PDF pp.112-113）: https://static.roland.com/assets/media/pdf/SC-88PRO_OM.pdf
- Roland公式SC-88Pro Owner's Manual（NRPN drum instrument parameters、PDF pp.141-142）: https://static.roland.com/assets/media/pdf/SC-88PRO_OM.pdf
- upstream rcm_ctrl_converter.js（pinned commit e7970973908ae2e49a64754a61fb1c395279f586）: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js

### 38.10 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。
- Section 36/37は履歴として残し、本節でSC-88Proによる補足と解釈の限定を明記。


## 39. GSDの2 Drum SetupとSC-88Pro MAP1/MAP2・Drum Setup A/Bのアドレス関係（2026-12-17）

### 39.1 調査目的

Section 38で未解決とした「GSD内の2 Drum SetupがSC-88Proのどのドラムマップ／Dump領域に対応するか」を、Roland公式SC-88Pro Owner's Manualの個別Parameter Transmission、Address Block Map、Bulk Dump表と、upstream `convertGsdToSysEx` の実コードで照合した。

重要な注意：SC-88Proの資料には「MAP1/MAP2」と「Drum Setup A/B」という別の表記がある。名称が似ているため同一視せず、アドレスの各バイトとマニュアル上の定義を分けて扱う。

### 39.2 SC-88ProのMAP1/MAP2定義

Roland公式マニュアルのDrum Setup Parameters（PDF p.200）には次の定義がある。

- `m` = Map number（0 = MAP1、1 = MAP2）
- `rr` = drum part note number（00h..7Fh、0..127）
- 個別Parameter addressは `41 mX rr` の形式。
- `41 m2 rr` = LEVEL
- `41 m4 rr` = PANPOT
- `41 m5 rr` = REVERB SEND LEVEL
- `41 m6 rr` = CHORUS SEND LEVEL

同じマニュアルのPart Parameter表（PDF p.198）では、`40 1x 15` USE FOR RHYTHM PARTの値を0=OFF、1=MAP1、2=MAP2と定義し、異なるPartで最大2つのDrum Mapを同時使用できると説明する。初期設定ではPart 10がMAP1である。

したがってSC-88ProではMAP1/MAP2は明確に2種類のDrum Mapであり、各PartをどちらのMapに割り当てるか設定できる。

### 39.3 Drum Setup A/BはMAP1/MAP2とは別の区分

Roland公式マニュアルのAddress Block Map（PDF p.193）は、個別Parameter Transmissionの領域をPart Group A/BおよびPort A/Bに分けて示す。Part Group AとBは16 Partずつのグループであり、Port A/Bの受信経路とも対応する。SC-88ProのMODE-2では二つの16-Part音源として動作する。

同マニュアルのBulk Dump表（PDF p.205）では、Drum SetupのBulk Dump領域を次のように記載する。

- `49 00 00 - 49 1F 7F`：DRUM SETUP A
- `59 00 00 - 59 1F 7F`：DRUM SETUP B

さらに、MIDI IN BからParameter Dump Requestを受けた場合はPATCH EXTENSION、SYSTEM/PATCH、DRUM SETUPについてA/Bが逆になると注記される。

ここでのDrum Setup A/Bは、マニュアルのAddress Block MapにあるPart Group A/B側の領域区分である。MAP1/MAP2の番号そのものではない。両者を同一視しない。

### 39.4 upstream GSD converterが実際に生成するアドレス

upstream commit `e7970973908ae2e49a64754a61fb1c395279f586` の `rcm_ctrl_converter.js` では、Drum Setupループは次の構造になっている。

- `i = 0, 1` の2回処理。
- 入力位置は `0x07D6 + i * 0x14C`。
- 各Setupから `0x148` bytesを読み取る。
- 4パラメータ（Level/Panpot/Reverb/Chorus）を取り出し、それぞれ128音配列のnote index 27..108へ配置する。
- 出力アドレスのmiddle byteには `i * 0x10` を加える。
- 出力のhigh byteは両方とも `0x49` のまま。

具体的な出力アドレスは次の通り。

| GSD側 | Level | Panpot | Reverb | Chorus |
|---|---|---|---|---|
| i=0 | 49 02 / 49 03 | 49 06 / 49 07 | 49 08 / 49 09 | 49 0A / 49 0B |
| i=1 | 49 12 / 49 13 | 49 16 / 49 17 | 49 18 / 49 19 | 49 1A / 49 1B |

各項目の前半64音・後半64音を2パケットに分割する。MAP2側ではmiddle byteがMAP1側より0x10大きい。

SC-88Pro個別Parameter表ではMAP番号m=0/1がアドレスmiddle byteの0x00/0x10差として表現される（例：`41 m2 rr`）。upstreamのBulk Dump出力でも、同じ0x10差を使って2つのGSD Setupを区別している。

### 39.5 対応関係の結論

**強い対応根拠がある：GSDの2 Setupは、SC-88ProでいうMAP1/MAP2に対応する構成として出力されている。**

根拠：

1. GSD converterは2つのSetupを読む。
2. 2つ目は、1つ目の出力アドレスに対してmiddle byteを0x10加算する。
3. SC-88Pro公式個別Parameter表はMap numberを0=MAP1、1=MAP2とし、個別アドレス形式のmiddle byteで区別する。
4. 公式Part Parameter表はMAP1/MAP2を別々のPartへ割り当て、同時使用できると説明する。
5. upstreamは2つのGSD Setupをどちらもhigh byte 49h（Drum Setup A側）へ出力しており、59h（Drum Setup B側）へは出力していない。

したがって、**「GSDの2 Setupは49hと59hへ一つずつ出力される」という解釈は誤り**。実際のupstream出力は49h領域内の2つのMap領域（middle byteの0x00系と0x10系）である。

ただし、ここでいう対応は、SC-88Proの公式アドレス構造とupstream出力の静的照合である。実機でGSDを読み込ませた結果やRecomposerの実機動作を観測したものではない。また、SC-55を含むすべてのGS音源がSC-88Proと完全に同じ二Map構造・受信挙動を持つとまでは一般化しない。

### 39.6 Section 38の表現に対する補正

Section 38では「SC-88Proの49h/59hはDRUM SETUP A/B」と記載したが、MAP1/MAP2との対応が未解決のまま残っていた。本節で次のように補足・限定する。

- 49h/59hはSC-88ProのBulk DumpにおけるDrum Setup A/B領域。
- MAP1/MAP2はDrum Setup ParametersのMap numberであり、個別Parameter addressではmiddle byteの0x00/0x10で区別される。
- upstream GSD converterは2つのSetupを49h側に出力し、middle byteの0x10差で分ける。
- 従ってGSDの2 Setupを49h/59hのA/Bと直接対応づけない。
- 公式マニュアルのBulk Dump表にある「Drum Setup A/B」と、Partごとの「MAP1/MAP2」は、異なるアドレス軸・機能の名称として扱う。

### 39.7 確度・未解決事項

- **確認済み（Roland公式SC-88Pro）:** MAP番号mは0=MAP1、1=MAP2。
- **確認済み（Roland公式SC-88Pro）:** Drum PartにMAP1/MAP2を割り当てられ、異なるPartで最大2つのDrum Mapを同時使用できる。
- **確認済み（Roland公式SC-88Pro）:** Drum Setup A/BのBulk Dump領域はそれぞれ49h/59h。
- **確認済み（upstream pinned source）:** GSDの2 Setupは両方とも49hへ出力され、2つ目はmiddle byteに0x10が加算される。
- **強い対応推定:** GSDの2 SetupはMAP1/MAP2に対応するよう出力されている。公式Map番号のアドレス差とupstreamの出力差が一致する。
- **否定できる解釈:** GSD Setup 1=49h、Setup 2=59hという対応づけ。
- **未確認:** SC-55/SC-55mkIIなど他機種におけるMAP1/MAP2の全パラメータ受信範囲とSC-88Proとの完全一致。
- **未確認:** GSDファイル仕様の一次資料が、2つのSetupを明示的に「MAP1/MAP2」と命名しているか。
- **未確認:** 実機でGSDの2 Setupを読み込ませた場合の各Mapへの反映。今回はソースと公式マニュアルの静的照合のみ。

### 39.8 参照資料

- Roland公式SC-88Pro Owner's Manual、Individual Parameter Transmission / Drum Setup Parameters（PDF p.200）: https://static.roland.com/assets/media/pdf/SC-88PRO_OM.pdf
- Roland公式SC-88Pro Owner's Manual、Part Parameters / USE FOR RHYTHM PART（PDF p.198）: https://static.roland.com/assets/media/pdf/SC-88PRO_OM.pdf
- Roland公式SC-88Pro Owner's Manual、Address Block Map（PDF p.193）: https://static.roland.com/assets/media/pdf/SC-88PRO_OM.pdf
- Roland公式SC-88Pro Owner's Manual、Bulk Dump / Parameter Dump（PDF p.205）: https://static.roland.com/assets/media/pdf/SC-88PRO_OM.pdf
- upstream `rcm_ctrl_converter.js` pinned commit `e7970973908ae2e49a64754a61fb1c395279f586`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js

### 39.9 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。
- Section 38の記述は履歴として残し、本節でMAP1/MAP2とDrum Setup A/Bの区別を明確化。


## 40. SC-55／SC-55mkII公式仕様によるMAP1/MAP2・Drum1/Drum2の確認（2026-12-17）

### 40.1 調査目的

Section 39ではSC-88ProのMAP1/MAP2とGSDの2 Setupの対応を確認した。残っていた課題は、SC-55側でもMAP1/MAP2が存在するか、2つのドラムセットを同時使用できるか、SC-88ProとのDrum Setupパラメータ構造が共通かという点である。

Roland公式SC-55 Owner's ManualおよびSC-55mkII Owner's ManualのMIDI Implementation／操作説明を確認した。

### 40.2 初代SC-55にもMAP1/MAP2が明記されている

Roland公式SC-55 Owner's ManualのDrum Setup Parameter表（冊子p.82相当）に、次が明記されている。

- `m`: Map number（0 = MAP1、1 = MAP2）
- `r`: drums part key number（00..7F）
- 個別Parameterのアドレスは `41 mX rr)。

個別パラメータは次の通り。

| Address | Parameter |
|---|---|
| `41 m1 rr` | PLAY KEY NUMBER |
| `41 m2 rr` | LEVEL |
| `41 m3 rr` | ASSIGN GROUP NUMBER |
| `41 m4 rr` | PANPOT |
| `41 m5 rr` | REVERB DEPTH |
| `41 m6 rr` | CHORUS DEPTH |
| `41 m7 rr` | Rx. NOTE OFF |
| `41 m8 rr` | Rx. NOTE ON |

従って、MAP1/MAP2の個別Drum Setup Parameterアドレス形式はSC-88Proだけの機能ではなく、初代SC-55公式仕様にも存在する。

### 40.3 初代SC-55のBulk DumpもMAP1/MAP2を持つ

同じSC-55公式マニュアルのBulk Dump表（冊子p.83相当）は、Drum Map Parameterについて次を記載する。

- 128音分（0x80 byte）
- nibblize後のデータサイズは `00 02 00`
- Bulk Dumpアドレスは `49 00 00`を基準に、Map番号をmiddle addressへ反映。
- 表の注記は `#: map number (0 - 1)`。

アドレス配置は次の通り。

- MAP1：`49 00..`～`49 0F..`
- MAP2：`49 10..`～`49 1F..`

この構造はupstream GSD converterの出力と一致する。upstreamはGSDの1つ目を`49 02..`等へ、2つ目をmiddle byte +0x10の`49 12..`等へ出力する。

### 40.4 初代SC-55でもDrum1/Drum2を同時に使える

Roland公式SC-55 Owner's Manualの操作説明（冊子pp.20-21相当）は、Part Modeを`Drum 1`または`Drum 2`に設定する手順を記載する。複数PartをDrum Partに設定でき、Drum Setの種類はDrum 1とDrum 2の2系統を同時に変更・使用できると説明している。

同じマニュアルのPart Parameter表（冊子p.79相当）は、`40 1n 15` USE FOR RHYTHM PARTを次のように定義する。

- 0 = OFF
- 1 = MAP1
- 2 = MAP2

従って、初代SC-55は単にMAP1/MAP2のParameterデータを受け取るだけではなく、PartをMAP1またはMAP2のDrum Partとして割り当てる機能を持つ。複数Partで最大2種類のDrum Setを同時に利用できるという操作説明とも整合する。

### 40.5 SC-55mkIIでも同じ基本構造を確認

Roland公式SC-55mkII Owner's Manualにも次が記載されている。

- Drum Setup ParameterのMap number：0=MAP1、1=MAP2。
- Drum Partのnote number：00h..7Fh（0..127）。
- 個別Parameter address：`41 mX rr`。
- Bulk DumpのDrum Setup Parameterは`49 m0..`～`49 mF..`をMAP1、`49 m10..`～`49 m1F..`をMAP2として扱う。
- Part ModeはDrum1/Drum2。
- 複数PartをDrum Partにできるが、同時に利用できるDrum Setの種類はDrum1/Drum2の2種類。

SC-55とSC-55mkIIの公式資料は、MAP1/MAP2およびDrum1/Drum2の基本構造で一致する。

### 40.6 SC-88Proとの比較

SC-88Pro公式マニュアルのDrum Setup Parameter表も次を定義する。

- `m=0`: MAP1、`m=1`: MAP2。
- note number 0..127。
- 共通の個別Parameter：PLAY NOTE NUMBER、LEVEL、ASSIGN GROUP、PANPOT、REVERB SEND、CHORUS SEND、Rx NOTE OFF、Rx NOTE ON。
- 追加で`41 m9 rr` DELAY SEND LEVEL（[88]拡張）。

SC-88ProのPart Mode説明もDrum1/Drum2を区別し、同じPart Modeに設定されたPartは同じDrum Setを共有し、最大2種類のDrum Setを同時使用できると説明する。

従って、SC-55／SC-55mkII／SC-88Proの3機種について、MAP1/MAP2とDrum1/Drum2の基本構造は公式資料上で一致する。SC-88Proには追加のDelay Send Levelがあるが、これは[88]拡張として区別する。

### 40.7 SC-88ProのSC-55/SC-88/Native Tone Mapとの区別

SC-88Proには、上記Drum Setup内のMAP1/MAP2とは別に、音色選択用のTone Map（SC-55 Map、SC-88 Map、Native Map）がある。

SC-88Pro公式マニュアルは`40 4x 00` TONE MAP NUMBERをCC#32（Bank Select LSB）に対応づけ、SC-55 Map／SC-88 Map／Native Mapを選択する機能として説明する。一方、Drum Setup Parameterの`m`はMAP1/MAP2である。

したがって、次の2つは別の選択軸である。

1. **Tone Map**：SC-55 Map／SC-88 Map／Native Map。音色バンク／音色マップ選択。
2. **Drum Map**：MAP1／MAP2。Drum Partの個別音色パラメータセット選択。

SC-88ProのSC-55 Mapを選択したことだけで、Drum MapがMAP1になる／MAP2になると解釈してはいけない。Drum PartのMap割当てはPart Mode／USE FOR RHYTHM PART側の設定である。

### 40.8 GSD converterとの対応・対象範囲

upstream GSD converterはGSD内の2つのDrum Setupを、SC-55公式資料に記載されたMAP1/MAP2のBulk Dump address構造に従う形で出力する。

- Setup 1：`49 02..`、`49 06..`、`49 08..`、`49 0A..`等。
- Setup 2：`49 12..`、`49 16..`、`49 18..`、`49 1A..`等。

SC-55のBulk Dump表はMap番号0/1を49hのmiddle addressで表現し、SC-55公式資料はDrum1/Drum2の同時使用も明記する。従って、Section 39のGSD 2 Setup→MAP1/MAP2対応推定は、SC-88ProだけでなくSC-55公式資料でも裏付けられる。

なお、SC-88ProのBulk Dumpには49h（Drum Setup A）と59h（Drum Setup B）という別の上位領域もある。これはSC-88ProのPart Group A/Bに対応する領域区分であり、MAP1/MAP2の区別とは異なる。upstream GSD converterは49h側にMAP1/MAP2の両方を出力し、59h側には出力しない。この点はSection 39の整理を維持する。

### 40.9 確度・未解決事項

- **確認済み（Roland公式SC-55）:** 初代SC-55のDrum Setup ParameterにMap number 0=MAP1、1=MAP2が存在する。
- **確認済み（Roland公式SC-55）:** SC-55のBulk Dumpは128音分のDrum Map Parameterを持ち、49hのmiddle addressでMap 0/1を区別する。
- **確認済み（Roland公式SC-55）:** SC-55はPart Mode Drum1/Drum2を持ち、2種類のDrum Setを同時に利用できる。
- **確認済み（Roland公式SC-55）:** USE FOR RHYTHM PARTは0=OFF、1=MAP1、2=MAP2。
- **確認済み（Roland公式SC-55mkII）:** MAP1/MAP2、128音、Drum1/Drum2、同時に利用できる2種類のDrum Setを明記。
- **確認済み（Roland公式SC-88Pro）:** MAP1/MAP2およびDrum1/Drum2を持つ。共通パラメータに加え[88]拡張Delay Send Levelを持つ。
- **確認済み（upstream pinned sourceとの照合）:** GSDの2 Setupの出力アドレスは、SC-55公式Bulk Dump表のMAP1/MAP2のmiddle address配置と一致。
- **結論:** SC-55を比較対象から外す必要はない。むしろGSDの2 SetupとMAP1/MAP2の対応を検証する上で、初代SC-55の公式資料が直接的な根拠になる。
- **未確認:** GSDファイル形式の一次資料が、2領域を明示的にMAP1/MAP2と呼んでいるか。現状は変換コードと音源公式仕様のアドレス構造が一致することによる対応確認。
- **未確認:** GSDの82値（note 27..108）の選定理由。音源側のMAP1/MAP2が128音を持つ事実とは別問題であり、Section 37/38の限定を維持する。
- **未確認:** SC-88ProのTone Map切替状態とDrum Mapの保存・初期化相互作用について、実機状態遷移の網羅的確認は未実施。

### 40.10 参照資料

- Roland公式SC-55 Owner's Manual、Drum Part操作説明（冊子pp.20-21）: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland公式SC-55 Owner's Manual、Part Parameter / USE FOR RHYTHM PART（冊子p.79相当）: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland公式SC-55 Owner's Manual、Drum Setup Parameter / Bulk Dump（冊子pp.82-83）: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland公式SC-55mkII Owner's Manual、Drum Part操作説明（冊子p.25）: https://cdn.roland.com/assets/media/pdf/SC-55MKII_OM.pdf
- Roland公式SC-55mkII Owner's Manual、Drum Setup Parameter / Bulk Dump（冊子pp.101-102）: https://cdn.roland.com/assets/media/pdf/SC-55MKII_OM.pdf
- Roland公式SC-88Pro Owner's Manual、Tone Map Number / Drum Setup Parameters（冊子p.199）: https://static.roland.com/assets/media/pdf/SC-88PRO_OM.pdf
- Roland公式SC-88Pro Owner's Manual、Part Mode / Drum1/Drum2（冊子pp.27, 143）: https://static.roland.com/assets/media/pdf/SC-88PRO_OM.pdf
- upstream `rcm_ctrl_converter.js` pinned commit `e7970973908ae2e49a64754a61fb1c395279f586`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js

### 40.11 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。
- Section 37～39の履歴は残し、本節でSC-55／SC-55mkII公式仕様による追加裏付けを記録。


## 41. GSD Drum Setup の82音／83音境界と末尾4バイトの再調査

### 41.1 既存upstream実装の範囲（再確認）

- pinned upstream `rcm_ctrl_converter.js` は、各Drum Setupについて `buf.slice(index, index + 0x148)` を読み込む。
- `0x148 = 328 = 82 × 4` bytesであり、各ノート4 bytes、82レコードを処理する。
- 先頭ノート番号を27として配列へ格納するため、処理対象はnote 27..108。
- 2 Setupの開始位置は `0x07D6` と `0x0922`、Setup間隔は `0x14C = 332 = 83 × 4` bytes。
- よって、各Setupの読み取り範囲 `0x148` の直後から次Setup開始まで、4 bytesが残る。2 Setup全体の領域は `0x298 = 664 = 2 × 0x14C` bytes。
- upstreamはこの末尾4 bytesを読み取り・出力していない。これはコードから確認できる事実であり、その4 bytesの意味までは説明しない。

### 41.2 ValleyBell RCPFormat.txt の記述

- ValleyBell/MidiConverters の固定コミット `af54e53696698c2f49f205fc9ed9068f1a82306d` にある `RCPFormat.txt` は、GSD Drum Setup領域を「2 drum sets, 14Ch bytes each」と記述する。
- 同資料は各Setupについて「82 drum notes (notes 27..108), 4 bytes each」とし、「83rd entry is unknown」と注記している。
- この記述は、upstreamの82レコード処理と一致する一方、83番目の4 bytesがSetupごとに存在することも認識している。
- 同資料末尾のMaster Fine/Coarse Tuning領域は別の領域であり、Drum Setupの83番目の4 bytesとは混同しない。

### 41.3 JMPlayerの独立調査による反証候補

- JMPlayerの形式調査文書 `docs/formats/en/rcp.md`（コミット `da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b`）は、303曲の参照MIDIとの比較を根拠に、Drum Mapを「note 27から83 notes」と記述する。
- 同文書は、2曲のGSDから生成したDrum Mapの16ブロックずつ、合計32ブロックが参照MIDIとbyte-identicalになったと報告している。
- 同文書に対応する `rcpfilehandler.cpp` は `k < 83` として読み取り、`n = 27 + k` に格納する。したがって第83レコードはnote 109に対応する。
- この実装は、upstreamが読み飛ばす各Setup末尾の4 bytes（`index + 0x148` ～ `index + 0x14B`）を第83レコードとして利用する。
- 同文書は303曲の参照MIDIを使った大規模な比較結果を提示しており、単なるファイルサイズからの推測より強い反証候補である。ただし、ここでは同文書の報告内容とコードを静的に確認した段階であり、当該サンプル一式を独立に再実行して検証したわけではない。
- JMPlayer文書はRCP v2の調査を対象とし、R36/G36等は未検証と明記している。この83レコード解釈をG36側へ一般化しない。

### 41.4 数値上の整合性

| 項目 | 値 | 意味 |
|---|---:|---|
| Setup stride | `0x14C` = 332 bytes | 83 × 4 bytes |
| upstream read length | `0x148` = 328 bytes | 82 × 4 bytes |
| trailing bytes per Setup | 4 bytes | 83番目の候補レコード |
| Setup 1 start | `0x07D6` | note 27開始 |
| Setup 2 start | `0x0922` | note 27開始 |
| 83rd record note index | 109 | 27 + 82 |
| both Setup total | `0x298` = 664 bytes | 2 × 83 × 4 |

- 数値だけでは83番目の意味は確定しないが、JMPlayerの参照MIDI照合結果と組み合わせると、note 109の4パラメータを格納するレコードという解釈が有力になる。
- 従来の「GSDは82音（27..108）」という説明は、upstreamが出力する範囲の説明としては正しい。一方、GSDファイルの物理レイアウト全体を表す説明としては不十分であり、83番目の候補レコードを除外していた。

### 41.5 STed資料の確認と未解決点

- STed v2.07のマニュアルは、GSDエディタとしてGE.x v0.60を外部起動することを記載するが、GSD Drum Setupのノート範囲や末尾レコードの意味は説明していない。
- 同マニュアルの「リズムアサイン」には32音のキーナンバー設定が記載されるが、これはSTedのリズムトラック編集機能の説明であり、GSDの83レコード形式を示す証拠ではない。
- SC-55公式資料のDrum Setupノート番号範囲0..127は、note 109を格納・送信できるアドレス範囲と矛盾しない。ただし、それだけでGSD末尾レコードの意味を証明するものではない。
- **未解決:** GSDがnote 27から始まる設計理由。83レコード（27..109）である可能性が高まったが、なぜnote 27を起点とするかは一次資料で確認できていない。
- **未解決:** upstreamが82レコードしか処理しない理由。仕様解釈の違い、歴史的な実装上の制限、単純な取りこぼしのいずれかは断定できない。
- **未解決:** 83番目の値が全てのGSDで通常のnote 109パラメータとして使われるか、旧形式・特定機種向けの互換領域なのか。JMPlayerの2サンプル比較は有力だが、全ファイル形式・全機種の一般仕様を証明するものではない。

### 41.6 暫定結論

- **確認済み:** upstreamは各Setupの82レコード（note 27..108）のみを変換し、Setup末尾の4 bytesを読み飛ばす。
- **確認済み:** ValleyBellの形式資料は末尾4 bytesを83番目の未知領域として記録している。
- **有力な独立検証結果:** JMPlayerはその4 bytesをnote 109の第83レコードとして扱い、303曲の参照MIDI調査のうち2曲のDrum Map全32ブロックをbyte-identicalに再構築したと報告している。
- **暫定判断:** GSDの物理レイアウトは「82音＋未知4 bytes」ではなく、「note 27..109の83レコード」である可能性が高まった。ただし、これはJMPlayerの独立調査結果に基づく暫定判断であり、GSD公式仕様として確定したわけではない。
- この差はupstreamとの同期レビュー上の重要な潜在差分である。現段階では製品コード・テストを変更せず、実データまたは参照MIDIによる再検証課題として残す。

### 41.7 参照資料

- upstream pinned `rcm_ctrl_converter.js`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js
- ValleyBell `RCPFormat.txt` pinned commit: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/RCPFormat.txt
- JMPlayer `docs/formats/en/rcp.md` pinned commit: https://github.com/jihodaya/jmplayer/blob/da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b/docs/formats/en/rcp.md
- JMPlayer `rcpfilehandler.cpp` pinned commit: https://github.com/jihodaya/jmplayer/blob/da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b/rcpfilehandler.cpp
- STed v2.07 `STED2.MAN`: https://github.com/cat2151/STed2.07m/blob/master/STED207/STED2.MAN
- STed v2.07 `SC55.DEF`: https://github.com/cat2151/STed2.07m/blob/master/STED207/SC55.DEF

### 41.8 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 42. GM1標準ドラム音域とSC-55／GS拡張範囲の関係

### 42.1 GM1の標準ドラム音域

- General MIDI Percussion Key Mapでは、MIDI Channel 10のノート番号35..81に標準ドラム音色を割り当てる。
- GM互換音源が必須として対応するのはこの範囲であり、資料は35..81以外の上下の追加音色や別キットが存在し得ることを明記している。
- 35..81は両端を含め47音。
- したがってGM1標準ドラム音域は、GSDの27..108（82音）全体とは一致しない。GM1範囲はGSD／GS側の広い範囲の内側に含まれる。
- Channel 10というGM1上の慣例と、GSDの2 Drum Setup／GSのMAP1・MAP2の選択は別概念である。GSDの2 mapをGM1の2 drum kitと同一視しない。

### 42.2 Roland SC-55公式ドラム音色表との照合

Roland SC-55 Owner's ManualのDrum Set Table（pp.69–71）では、次の範囲が確認できる。

- Standard/Jazz等の通常ドラムセット表はnote 27..88を掲載する。
- SFX set（PC57）はnote 39..84。
- CM-64/32L set（PC128）はnote 34を無音として掲載し、note 35..108に音色を割り当てる。
- よってSC-55のこれらのドラムセット表を横断した最小・最大note番号は27..108となる。
- 27..108は82個の整数ノート番号であり、upstreamがGSDから読み込む82レコード（note 27..108）と完全に一致する。
- 特に、GM1の標準範囲35..81だけでなく、SC-55 Standard/Jazz側の低域拡張（27..34）とCM-64/32L互換側の高域拡張（82..108）を含めると、27..108という連続範囲になる。
- CM-64/32L setの説明は「MT-32 drum set with SFX sounds added」とされ、GM1標準だけではないRoland独自の互換・拡張音域を含む。

### 42.3 GSDの82レコードとの対応仮説

- GSDのDrum Setup 1/2は各ノートに4パラメータを持ち、upstreamはnote 27..108へ展開する。
- SC-55公式の複数Drum Set表を横断した音域27..108と一致するため、GSDの82レコードはSC-55のドラム音色・互換セットが実際に使用する連続ノート範囲を対象に設計された可能性が高い。
- この説明なら、GM1の35..81はその範囲の標準互換サブセットであり、27..34と82..108はGS／Roland拡張やCM-64/32L互換を含めるための余白として理解できる。
- ただし、SC-55の音色表の範囲とGSDの保存範囲が一致することは強い状況証拠であり、GSD形式の設計者がその音色表を根拠に82レコードを決めたという一次資料は未発見。設計意図そのものは未確定。

### 42.4 83番目（note 109）についての再評価

- SC-55公式CM-64/32Lドラムセット表はnote 108 Bubbleまでを掲載し、note 109を掲載しない。
- SC-55公式Standard/Jazz等の表もnote 88までであり、SFXはnote 84まで。
- したがって、公式マニュアルで確認できるSC-55内蔵ドラムセットの範囲は27..108で、note 109は掲載範囲外。
- 一方、SC-55のDrum Setup個別パラメータ自体はnote 0..127を扱える。よって「内蔵セット表にない」ことは「note 109にユーザー設定できない」ことを意味しない。
- ValleyBellの形式資料は各Setupの末尾4 bytesを83番目の未知領域と記録する。
- JMPlayerの独立調査はその4 bytesをnote 109の第83レコードとして扱い、2曲分の参照MIDIに対する32ブロックのbyte-identical再構築を報告する。
- これらは必ずしも矛盾しない。GSDがnote 109のパラメータ領域を確保していても、SC-55の内蔵プリセット音色表にnote 109の音色が掲載されていない可能性はある。また、JMPlayerのサンプルでnote 109の値が実際にどのような役割を果たすかは別途確認が必要。
- 現時点では、GSDの物理レコード数が83である可能性と、upstreamの変換対象がSC-55内蔵ドラム音色表に一致する82音である事実を分けて扱う。

### 42.5 現時点の整理

| 観点 | 範囲 | 音数 | 意味 |
|---|---:|---:|---|
| GM1標準ドラム | 35..81 | 47 | GM互換音源が標準対応する範囲 |
| SC-55 Standard/Jazz等 | 27..88 | 62 | Roland GSドラムセット表 |
| SC-55 SFX | 39..84 | 46 | Roland拡張セット |
| SC-55 CM-64/32L | 35..108 | 74 | MT-32系＋SFX互換セット |
| upstream GSD出力 | 27..108 | 82 | 上記SC-55セット群を横断する連続範囲 |
| JMPlayerのGSD解釈 | 27..109 | 83 | 83番目をnote 109として出力する独立実装 |

### 42.6 暫定結論と未解決事項

- **確認済み:** GM1標準ドラムはChannel 10のnote 35..81（47音）。
- **確認済み:** SC-55公式マニュアルの内蔵Drum Set表は、通常セットnote 27..88、SFX note 39..84、CM-64/32L note 35..108を掲載する。
- **確認済み:** これらSC-55内蔵セット群を横断した連続範囲27..108は82音で、upstreamのGSD出力範囲と一致する。
- **有力仮説:** GSDの82音はGM1だけを対象とするのではなく、GM1互換範囲を含むSC-55／GSの内蔵ドラムセットおよびCM-64/32L互換音域を包含するための範囲である。
- **未確定:** GSDの設計者がSC-55音色表の27..108を直接参照してレコード数を定めたかどうか。
- **未確定:** JMPlayerがnote 109として扱う末尾レコードが、実際のGSDサンプルでどの値を持ち、参照MIDI上でどのSysExデータに対応するか。
- **未確定:** GM1以外のGM2／GS／機種固有拡張のドラムノート範囲がGSD設計にどこまで影響したか。今回確認したGM1資料だけでGM2の範囲は論じない。

### 42.7 参照資料

- General MIDI Percussion Key Map（GM1 note 35..81）: https://midimusic.github.io/tech/midispec.html
- Roland SC-55 Owner's Manual, Drum Set Table pp.69–71: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland SC-88ST Pro Owner's Manual, SC-55 Drum Set Appendix pp.96–97: https://cdn.roland.com/assets/media/pdf/SC-88ST_PRO_OM.pdf
- Roland SC-55 Drum Setup Parameter（note 00..7F）: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- ValleyBell `RCPFormat.txt` pinned commit: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/RCPFormat.txt
- JMPlayer RCP/GSD format notes: https://github.com/jihodaya/jmplayer/blob/da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b/docs/formats/en/rcp.md

### 42.8 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 43. GM Channel 10とGS Drum Partの構造的な違い

### 43.1 GM1のChannel 10規則

- GM1 Percussion Key MapはMIDI Channel 10をパーカッション用として定義し、note 35..81を標準ドラム音域とする。
- GM1のChannel 10規則は「MIDIチャンネル番号」に対する規則であり、GSの内部Part番号やDrum Map番号を直接定義するものではない。
- GM1標準のChannel 10は、ワイヤ上のMIDI channel nibbleでは0-basedの9に相当する。

### 43.2 SC-55ではDrum PartとMIDI受信チャンネルを別々に設定できる

- SC-55 Owner's Manualは、初期設定でPart 10（MIDI receive channel 10）がDrum Partであると説明する。
- 同じ説明の中で、Drum Part numberを変更する操作を示し、任意のPartを選択してPart ModeをDrum 1またはDrum 2にできるとしている。
- マニュアルは「Numerous parts can be set in the drum part」とし、複数PartをDrum Partにできる一方、Drum Set typeはDrum 1／Drum 2の2種類を共有する構成を説明している。
- SC-55はPartごとのMIDI receive channelも1..16またはOffへ変更できる。
- よって、GS/SC-55では「Part 10がDrum Part」というのは初期設定であり、GM1のChannel 10予約規則のような固定条件ではない。
- SC-55ST公式マニュアルのPart Parameter表は、Partごとの `40 1x 15` を `USE FOR RHYTHM PART` と定義し、0=OFF、1=MAP1、2=MAP2としている。さらにMIDI receive channelは別のPart Parameter `40 1x 02` に定義されている。
- したがってGSでは、少なくともパラメータ仕様上、PartのDrum Map選択とPartのMIDI受信チャンネル設定は独立した項目である。

### 43.3 GSDのPart Blockにも同じ分離がある

- upstream `rcm_ctrl_converter.js` のGSD変換処理は、16 Part Blockを個別に処理する。
- GSD Part Blockの `+0x02` はMIDI Channelとして読み取られ、GS Part ParameterのRx Channelへ変換される。
- 同じGSD Part Blockの `+0x15` はUse For Rhythm Partとして読み取られ、GS Part ParameterのDrum Map選択へ変換される。
- upstreamは `bytes[0x15]` からMAP値（0=OFF、1=MAP1、2=MAP2）を組み立て、PartごとのGS Part Parameterに格納する。
- このためGSDのデータ構造自体が、MIDI受信チャンネルとDrum Map指定を別フィールドとして保持している。
- これはGM1の「Channel 10ならパーカッション」という単純なチャンネル規則とは異なる、GS固有のPartベース構造である。

### 43.4 GM互換性との関係

- SC-55の初期設定ではPart 10がMIDI Channel 10を受信し、Drum Map MAP1を使う。これによりGM1のChannel 10パーカッションデータを自然に受け取れる。
- GSではPartを別の受信チャンネルへ変更し、そこをDrum Partとして利用することもできる。したがって、Channel 10以外でドラムを鳴らすことはGS仕様上可能。
- 複数PartをDrum Partに設定できるが、SC-55ではDrum Set typeはMAP1/MAP2の2種類を共有する。複数Partが同じMAP1またはMAP2を使うことができる。
- これは「GM1 Channel 10」と「GS MAP1」を同じ意味として扱えないことを示す。GM1 Channel 10はチャンネル用途の規則、GS MAP1/MAP2はPartに割り当てるドラム音色マップである。
- GSDが2つのDrum Setupを持つことは、GM1にドラムチャンネルが1つしかないことと矛盾しない。GS側では2つのMapを異なるPart／受信チャンネルへ割り当てられるためである。
- ただし、GSDの2 SetupをMAP1/MAP2へ対応させる具体的な割り当てはSection 39/40の調査結果に基づく。GM1のChannel 10仕様だけからその対応関係を導くことはできない。

### 43.5 現時点の結論

- **確認済み:** GM1はChannel 10をパーカッション用として定義する。
- **確認済み:** SC-55の初期設定はPart 10／MIDI Channel 10／MAP1。
- **確認済み:** SC-55では任意のPartをDrum 1またはDrum 2へ設定でき、複数PartをDrum Partにできる。
- **確認済み:** SC-55のPartごとのDrum Map選択（`40 1x 15`）とMIDI Rx Channel（`40 1x 02`）は別パラメータ。
- **確認済み:** upstream GSD変換器も、GSD Part Blockの `+0x02`（MIDI Channel）と `+0x15`（Use For Rhythm Part）を別々にGS Part Parameterへ変換する。
- **有力な解釈:** GSDはGM1のChannel 10固定方式をそのまま保存する形式ではなく、GSの柔軟なPart／Drum Map割り当てを保存する形式である。GM1互換は初期設定のPart 10／Channel 10／MAP1を通じて実現される。
- **未解決:** GSDファイル群で、Part 10以外のPartにDrum Mapが割り当てられた実例がどの程度あるか。仕様上可能であることと、実データで一般的であることは分けて調べる必要がある。
- **未解決:** GSDのMAP2が実際の曲データでどのように使われるか、特にPart 10以外のチャンネルで使用する例があるか。サンプルGSDの解析が必要。
- **未解決:** GM2の追加ドラムキット仕様が、GSDの2 Map構造や設計に直接影響したか。今回の資料だけでは結論を出さない。

### 43.6 参照資料

- General MIDI Percussion Key Map: https://midimusic.github.io/tech/midispec.html
- Roland SC-55 Owner's Manual, Drum Part selection and reassignment, pp.20–21: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland SC-55 Owner's Manual, MIDI receive channel per Part: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland SC-55 Owner's Manual, Part Parameters `40 1n 02` and `40 1n 15`: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland SC-55ST Owner's Manual, `USE FOR RHYTHM PART` and MAP1/MAP2: https://cdn.roland.com/assets/media/pdf/SC-55ST_OM.pdf
- upstream pinned `rcm_ctrl_converter.js`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js

### 43.7 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 44. 公開TEST.GSDサンプルの実体確認と証拠能力

### 44.1 公開サンプルの発見

- 公開リポジトリ `ruliciamisaki/rcp2mid-web-public` の `samples/` に `TEST.GSD` と `sample_loop.rcp` が存在する。
- READMEは `sample_loop.rcp` を「無限ループ + 小節リピート + GSD参照」、`TEST.GSD` を音源設定ファイルとして列挙している。
- 同じREADMEのファイル構成説明は、`samples/` を「動作確認用に生成した合成テストデータ」と明記している。
- よって、これらは実在ユーザーのRecomposer制作物や実機から吸い出したGSDの証拠ではなく、公開ソフトウェアの動作確認用fixtureとして扱う必要がある。

### 44.2 バイナリと参照関係の確認

- `TEST.GSD` のサイズは2,673 bytesで、`0x0A71` bytes（Section 29/31で確認したupstreamの最小長）と一致する。
- ヘッダには `COME ON MUSIC` と `GS CONTROL 1.0` があり、upstream GSD識別条件と一致する。
- `sample_loop.rcp` はRCP2形式で、ヘッダのGSDファイル名フィールド（0x1D6..0x1E5）に `TEST.GSD` を指定している。
- したがって、ファイル識別とRCPからのサイドカーファイル参照を確認するfixtureとしては利用できる。

### 44.3 Part Blockの値を実データの証拠に使えない理由

- upstreamのGSD変換器はPart Blockを `0x0036 + i * 0x7A` から16個読み、各Blockの `+0x02` をMIDI Rx Channel、`+0x15` をUse For Rhythm Partの入力として扱う（Section 43参照）。
- TEST.GSDの各Part Blockから当該2 byteをそのまま読むと、`+0x02` は次の並びになる：
  `08 5E 34 0A 60 36 0C 62 38 0E 64 3A 10 66 3C 12`
- `+0x15` は次の並びになる：
  `0D 63 39 0F 65 3B 11 67 3D 13 69 3F 15 6B 41 17`
- これらはバイナリ上のraw byte値であり、ここではチャンネル番号やMAP番号に読み替えない。READMEが全サンプルを合成テストデータと明記しているため、実際のユーザー設定の分布や、Part 10以外のDrum Partの実例を示す証拠にはならない。
- 特に `+0x15` のraw値をそのままMAP1/MAP2の実使用例として数えることはできない。upstream変換コードのビット抽出後の値と、fixtureのraw値の意味づけを分ける必要がある。

### 44.4 公開資料検索の結果

- `"COME ON MUSIC" "GS CONTROL 1.0"` を手掛かりに公開コード・資料を検索すると、ValleyBellの `RCPFormat.txt`、`rcp2mid.c`、および複数の独立実装が見つかる。
- しかし今回の検索では、Part 10以外のドラム割り当てやMAP1/MAP2の併用状況を確認できる、出所の明確な実ユーザーGSDファイルは得られなかった。
- これは「そのようなGSDが存在しない」という意味ではない。現時点で入手できた資料に実例がない、という限定的な結果である。

### 44.5 現時点の結論と次の調査

- **確認済み:** 公開されたTEST.GSDは正しい識別ヘッダと最小長を持ち、RCPサンプルからファイル名参照されている。
- **確認済み:** 公開リポジトリ自身がsamplesを合成テストデータと説明している。
- **確認済み:** そのためTEST.GSDはGSD読み込み・変換経路の確認には使えるが、実際のRecomposer利用者がどのPartへMAP1/MAP2を割り当てたかを示す実例には使えない。
- **未解決:** 実際にRecomposer/SC-55で作成されたGSDにおけるPart 10以外のDrum Partの使用例。
- **未解決:** 実際の曲データでMAP1とMAP2を同時使用する例、およびChannel 10以外の受信チャンネルにDrum Partを割り当てた例。
- **次の方針:** 合成fixtureのraw値をこれ以上実使用統計へ転用せず、出所が確認できる実GSDまたは当時の公式・一次資料を探す。入手できない場合は、仕様上可能であることと、実際に使われた頻度・実例の有無を区別したまま記録する。

### 44.6 参照資料

- 公開サンプルリポジトリREADME（samplesを合成テストデータと明記）: https://github.com/ruliciamisaki/rcp2mid-web-public/blob/main/README.md
- TEST.GSD: https://github.com/ruliciamisaki/rcp2mid-web-public/blob/main/samples/TEST.GSD
- sample_loop.rcp: https://github.com/ruliciamisaki/rcp2mid-web-public/blob/main/samples/sample_loop.rcp
- upstream pinned GSD converter: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js
- ValleyBell RCPFormat.txt: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/RCPFormat.txt

### 44.7 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 45. GSD Part BlockのDrum Map値をビット単位で追跡

### 45.1 upstreamの実際の変換式

- upstream pinned `rcm_ctrl_converter.js` の `convertGsdToSysEx()` は、各Part Blockを `0x0036 + i * 0x7A` から取得する。
- `makeSysExsForPatch()` 内で、Part Blockの `+0x02` をRx Channel値としてnibblizeし、GS Part Parameterへ格納する。
- `+0x13`、`+0x14`、`+0x15` は、GS Part ParameterのData byteに対応する2つのnibbleへ組み立てられる。
- 具体的な式は次のとおり：
  `nibble10 = ((bytes[0x13] & 0x01) << 3) | ((bytes[0x15] & 0x03) << 1) | ((bytes[0x15] > 0) ? 0x01 : 0x00)`
  `nibble11 = bytes[0x14] & 0x03`
- GS SysExのデータは7-bit値を上位／下位nibbleへ分割して送るため、上記のnibble10/nibble11はGS Part Parameterの値の一部を構成する。

### 45.2 +0x15の意味を分解

- `bytes[0x15] & 0x03` がMAP選択フィールド（2 bit）。
- `bytes[0x15] > 0` がDrum Partとして有効にするフラグ（1 bit）。
- したがって、upstreamが想定する公式値0..2については次の対応になる：

| GSD Part Block +0x15 | MAP選択ビット | Drum Part有効ビット | GS上の意味 |
|---:|---:|---:|---|
| 0 | 0 | 0 | OFF（通常Part） |
| 1 | 1 | 1 | MAP1 |
| 2 | 2 | 1 | MAP2 |

- 重要：`+0x15` の値をそのままGSへ送るわけではない。MAP番号とDrum Part有効状態を別ビットとして組み立てている。
- 公式仕様の許容値は0..2。upstreamコードは値域検証をせず、下位2 bitとゼロ判定で符号化する。
- そのため、raw値3はMAPフィールド3＋有効フラグ1となり、公式のOFF/MAP1/MAP2定義には含まれない。3以上の値を有効なMAPとして解釈してはならない。異常値の扱いはGSD形式仕様の確認が必要。
- `+0x13` bit0は同じnibbleのbit3へ入り、Mono/Poly Modeの一部を構成する。`+0x14` bit0..1は次のnibbleへ入り、Assign Modeとなる。従って、+0x15だけを単独のGSパラメータbyteとして見ると誤解する。

### 45.3 Roland公式仕様との照合

- Roland SC-55mkII Owner's ManualのPart Parameter表は、`40 1x 15` を `USE FOR RHYTHM PART` とし、値0=OFF、1=MAP1、2=MAP2と定義する。
- 同マニュアルは初期設定について、Part 10（MIDI CH=10、block x=0）がMAP1、他のPartはOFFと記載する。
- Roland SC-55ST Owner's Manualは、異なるPartでMAP1とMAP2を同時に使用できると明記する。初期設定はPart 10がMAP1、他Partは通常Part。
- SC-55STのPart Parameter表でも、`40 1x 15` の定義は0=OFF、1=MAP1、2=MAP2。
- SC-55のPart Parameter表は、`40 1x 02` をRx Channel（1..16、OFF）として別に定義する。Part番号とBlock番号の対応表もあり、Part 10のBlock番号だけ0、Part 1..9は1..9、Part 11..16はA..F。
- よって、MAP指定はMIDI Rx Channelとは独立したPart属性である。Part 10／Channel 10／MAP1は初期値であり、固定ルールではない。

### 45.4 GSDの2 Drum Setupとの関係

- upstreamはGSDのDrum Setupを2つ読み、同じGS Drum Map Parameter領域 `0x49` へ出力する。
- Setup 1はmiddle addressに `0x02..0x0B`、Setup 2は `0x12..0x1B` を使い、同じParameter種類のMAP番号違いとしてアドレスを分ける。
- Roland公式SC-55のDrum Setup Parameter表は、`m` をMap number（0=MAP1、1=MAP2）と定義し、個別ドラム音の設定アドレスを `41 m1..m8 rr` とする。
- したがって、GSDの2つのDrum SetupをMAP1/MAP2へ対応づけるSection 39/40の解釈は、公式のMAP番号とupstreamアドレス構造の双方に整合する。
- SC-55ST公式マニュアルによれば、MAP1とMAP2は異なるPartで同時使用できる。GSDの2 Setupは、GM1のChannel 10ひとつだけに従属するデータではなく、GSの複数Partへ割り当て可能な2種類のDrum Mapデータと考えられる。

### 45.5 ここまでの結論

- **確認済み:** GSD Part Blockの `+0x15` は、upstreamでMAP選択2 bitとDrum Part有効1 bitに分解される。
- **確認済み:** GSD Part Blockの `+0x02` は別途Rx ChannelフィールドとしてGS Part Parameterへ変換される。
- **確認済み:** Roland公式仕様のMAP値は0=OFF、1=MAP1、2=MAP2。
- **確認済み:** SC-55STは異なるPartでMAP1/MAP2を同時使用可能。
- **確認済み:** 初期設定ではPart 10／Channel 10がMAP1で、他Partは通常Part。
- **有力な解釈:** GSDはPartごとに「受信チャンネル」と「MAP1/MAP2/OFF」を保持し、2つのMapデータ本体を別々に格納する形式。
- **注意:** upstreamはGSD `+0x15` の範囲検証を行わない。値3以上の意味は仕様上未確定であり、正常値として扱わない。
- **未解決:** GSDの正式なフィールド仕様書で、`+0x15` の有効値・予約値・ビット定義を直接確認できる一次資料。
- **未解決:** 実ユーザー作成GSDで、Part 10以外にMAP1/MAP2が割り当てられた実例。Section 44のTEST.GSDは合成fixtureのため証拠に使えない。

### 45.6 参照資料

- Roland SC-55mkII Owner's Manual, Part Parameter `40 1x 15`: https://cdn.roland.com/assets/media/pdf/SC-55MKII_OM.pdf
- Roland SC-55ST Owner's Manual, MAP1/MAP2 simultaneous use: https://cdn.roland.com/assets/media/pdf/SC-55ST_OM.pdf
- Roland SC-55 Owner's Manual, Part Parameter / Drum Setup Parameter: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- upstream pinned `rcm_ctrl_converter.js`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js

### 45.7 Section 43の表現補足

- Section 43で「GSD Part Blockの `+0x15` はUse For Rhythm Partの入力」とした点は正しいが、raw byteがMAP番号そのものという意味ではない。
- 正確には、upstreamが `+0x15` の下位2 bitをMAP選択に、`+0x15 > 0` をDrum Part有効フラグに使用し、GS Part Parameter `40 1x 15` 相当の値を構成する。
- Section 43の「別フィールドとして保持」という説明は、GSD上の `+0x02` と `+0x15` が独立した入力フィールドである、という意味で維持する。

### 45.8 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 46. GSDのRx Channel値とPart／Block番号の対応

### 46.1 GSD Part Block +0x02 → GS Rx Channel

- upstream pinned `rcm_ctrl_converter.js` の `makeSysExsForPatch(bytes, ...)` は、Part Blockの `bytes[0x02]` を `nibblize(bytes[0x02])` で2 nibbleに分け、GS Part Parameterのデータ列へ配置する。
- `+0x02` に対してチャンネル番号の加算・減算・並べ替え・OFF変換は行わない。nibble化はGS Bulk Dumpのデータ表現に合わせる処理で、元の8-bit値自体は変えていない。
- Roland公式SC-55 Owner's ManualのPart Parameter表では、`40 1n 02` が `Rx. CHANNEL`、値域は `00..10`、説明は「1 - 16, OFF」。
- よって、コード経路と公式値域を照合すると、GSD Part Block `+0x02` はGS Rx Channel値を同じ数値で保持するフィールドと解釈できる。
- 対応は次のとおり：

| GSD +0x02 / GS Data | 意味 |
|---:|---|
| `0x00` | MIDI Channel 1 |
| `0x01` | MIDI Channel 2 |
| ... | ... |
| `0x0E` | MIDI Channel 15 |
| `0x0F` | MIDI Channel 16 |
| `0x10` | OFF |

- 注意：これはGS Part Parameterの値の意味であり、MIDIメッセージのstatus byteに使う0-based channel nibbleとは別の表現。例えばGSデータ値 `0x00` はMIDI Channel 1を表す。

### 46.2 Part Blockの配列順とGS Block番号

- upstreamのGSD変換はPart Blockをファイル上の順番 `i=0..15` で読み、GS Patch Parameterのアドレス算出時に次の対応配列を使う：
  `[1,2,3,4,5,6,7,8,9,0,10,11,12,13,14,15]`
- これはファイル上のPart Block順（Part 1～16）を、GSのBlock番号へ変換する表。
- Roland公式SC-55 Owner's Manualは、GS Patch Parameterの `n` をBlock number 0..Fと定義し、Partとの対応を明記している：
  - Part 1 → Block 1
  - Part 2..9 → Block 2..9
  - Part 10 → Block 0
  - Part 11..16 → Block A..F
- 従って、GSD Block index 9（10番目のPart Block）がGS Block 0（Part 10）へ送られ、index 0..8がBlock 1..9、index 10..15がBlock A..Fへ送られる。
- 重要：GS Block番号はPart Parameterのアドレス選択子であり、MIDI Rx Channel値ではない。Part 10がBlock 0だからといって、MIDI Channel 1へ変換されるわけではない。受信チャンネルは独立した `+0x02` の値で決まる。

### 46.3 ValleyBell実装との照合

- ValleyBell/MidiConverters `rcp2mid.c`（pinned commit `af54e53696698c2f49f205fc9ed9068f1a82306d`）の `GsdPartParam2BulkDump()` も、`partData[0x02]` を `partMem[0x04]` へ直接コピーし、コメントを `Rx. Channel` としている。
- 同関数は `partData[0x15]` を次の形で変換する：
  `((partData[0x15] & 0x03) << 5) | (partData[0x15] ? 0x10 : 0x00)`
  これはupstreamのMAP選択bit＋Drum Part有効bitの組み立てと一致する（GS Bulk Dumpの8-bit値としてのbit位置）。
- ValleyBellの `Gsd2MidTrk()` は、GSD Part Blockの順番を保って `partParams[curChn * 0x7A]` を読み、GSアドレス用には `CHN2PART` 配列 `[1,2,3,4,5,6,7,8,9,0,A,B,C,D,E,F]` を使う。
- したがって、Part 10だけBlock 0へ移す対応は、upstreamとValleyBellの両実装で一致する。
- これは2つの実装のコード上の一致を示す。両者が同じRecomposer仕様資料を参照したか、完全に独立した実機検証を行ったかまでは、このコードだけでは断定しない。

### 46.4 受信チャンネルとDrum Mapの独立性

- GSD Part Block内では、`+0x02` がRx Channel、`+0x15` がUse For Rhythm Partに使われる。
- upstreamはそれぞれをGS Part Parameterの別フィールドへ符号化する。
- Roland公式SC-55表でも、`40 1n 02`（Rx Channel）と `40 1n 15`（Use For Rhythm Part）は別アドレス。
- したがって、次の3つは区別する必要がある：
  1. GSD配列のPart Block index（0..15）
  2. GS Patch ParameterアドレスのBlock番号（Part 10だけ0、その他は1..F）
  3. MIDI Rx Channel値（0..16、0..15がChannel 1..16、16がOFF）
- Drum Map選択（OFF/MAP1/MAP2）はさらに別のPart属性であり、Rx ChannelやBlock番号から推定できない。

### 46.5 確認済み事項・未解決事項

- **確認済み:** upstreamはGSD `+0x02` をRx Channel値として直接GS Patch Parameterへ格納する。変換はnibble化のみ。
- **確認済み:** Roland公式SC-55の `40 1n 02` は値 `00..10`、意味はChannel 1..16およびOFF。
- **確認済み:** GSDのPart Block配列はPart 1..16順で、GS Blockアドレスへ変換する際にPart 10をBlock 0へ移す。
- **確認済み:** ValleyBell実装も `+0x02` をRx Channelとして直接コピーし、Part 10→Block 0の対応を使う。
- **確認済み:** Rx Channel、Block番号、Drum Map指定はそれぞれ別の概念・フィールド。
- **未解決:** GSD形式の一次仕様書に、`+0x02` の許容値・予約値が明記されているか。現時点ではRoland GS側の正式パラメータ表と変換コードの一致から解釈している。
- **未解決:** 実ユーザーGSDでChannel OFFやPart 10以外のDrum Part設定が使われた実例。Section 44のTEST.GSDは合成fixtureなので実利用例の根拠にはしない。

### 46.6 参照資料

- Roland SC-55 Owner's Manual, MIDI Implementation, Patch Parameters: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- upstream pinned `rcm_ctrl_converter.js`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js
- ValleyBell/MidiConverters pinned `rcp2mid.c`: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/rcp2mid.c

### 46.7 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 47. GSD Part BlockのMono/Poly・Assign Mode・Rhythm Part bit packing

### 47.1 Roland公式GS Part Parameterとの対応

Roland公式SC-55 Owner's ManualのPart Parameter表は、次の3項目を独立したアドレスとして定義する。

| GS Address | Parameter | Data値 | 意味 |
|---|---|---|---|
| `40 1n 13` | MONO/POLY MODE | `00..01` | `00=Mono`、`01=Poly` |
| `40 1n 14` | ASSIGN MODE | `00..02` | `00=SINGLE`、`01=LIMITED-MULTI`、`02=FULL-MULTI` |
| `40 1n 15` | USE FOR RHYTHM PART | `00..02` | `00=OFF`、`01=MAP1`、`02=MAP2` |

- ここで `n` はPartのGS Block番号。Block番号とMIDI Rx Channelは別のフィールドである（Section 46）。
- `+0x13` はMono/Poly Mode、`+0x14` はAssign Mode、`+0x15` はRhythm Partの使用設定に対応する。
- 公式表の値域はそれぞれ1 bit、2 bit、2 bitで表現可能な範囲と整合する。
- SC-55の公式表はMono/Poly Modeの値域を00..01、Assign Modeを00..02、Use for Rhythm Partを00..02と定義する。

### 47.2 upstreamのnibble構成

upstream pinned `rcm_ctrl_converter.js` の `makeSysExsForPatch(bytes, ...)` は、Part Parameterのnibble列10・11を次の式で作る。

```js
nibbles.push(
  ((bytes[0x13] & 0x01) << 3) |
  ((bytes[0x15] & 0x03) << 1) |
  ((bytes[0x15] > 0) ? 0x01 : 0x00),
  bytes[0x14] & 0x03
);
```

各nibbleの意味は次のとおり。

- nibble 10のbit 3：GSD `+0x13` のbit 0（Mono/Poly Mode）。
- nibble 10のbit 2..1：GSD `+0x15` の下位2 bit（Rhythm Map選択値）。
- nibble 10のbit 0：GSD `+0x15` が0より大きいかどうか（Rhythm Part有効フラグ）。
- nibble 11のbit 1..0：GSD `+0x14` の下位2 bit（Assign Mode）。
- nibble 11のbit 3..2：この式では常に0。

この後、upstreamはnibble列をGS Bulk Dumpのデータとして送る。したがって、ここでのnibble 10・11はGSの8-bit値を上位・下位nibbleに分けた構成に相当する。

### 47.3 ValleyBell実装とのbyte単位の照合

ValleyBell/MidiConvertersの `GsdPartParam2BulkDump()` は、GS Part Parameterのbyte `partMem[0x05]` を次のように組み立てる。

```c
partMem[0x05] = (partData[0x13] & 0x01) << 7;
partMem[0x05] |= ((partData[0x15] & 0x03) << 5) |
                 (partData[0x15] ? 0x10 : 0x00);
partMem[0x05] |= (partData[0x14] & 0x03);
```

upstreamの2 nibbleを上位・下位の順に結合すると、次のbyteになる。

```text
(nibble10 << 4) | nibble11
= ((+0x13 & 1) << 7)
  | ((+0x15 & 3) << 5)
  | ((+0x15 > 0) ? 0x10 : 0)
  | (+0x14 & 3)
```

これはValleyBellの `partMem[0x05]` の式と一致する。

- upstream：GSデータbyteを2つのnibbleとして直接構成する。
- ValleyBell：8-bit byteを構成した後、`Bytes2NibblesHL()` で上位・下位nibbleへ分割する。
- 両者は実装表現こそ異なるが、入力値に対するbit配置は同じ。
- ValleyBellのコメントも、各bit領域を `Mono/Poly Mode`、`Rhythm Part Mode`、`Assign Mode` と区別している。

### 47.4 正常値での対応例

| GSD +0x13 | GSD +0x14 | GSD +0x15 | GS Part設定byte | 解釈 |
|---:|---:|---:|---:|---|
| `0` | `0` | `0` | `0x00` | Mono / Single / Rhythm OFF |
| `1` | `0` | `0` | `0x80` | Poly / Single / Rhythm OFF |
| `1` | `1` | `0` | `0x81` | Poly / Limited-Multi / Rhythm OFF |
| `1` | `2` | `1` | `0xB2` | Poly / Full-Multi / MAP1 |
| `1` | `2` | `2` | `0xD2` | Poly / Full-Multi / MAP2 |

- 例のbyte値は、上記の変換式を静的に評価したもの。コンバーター実行結果や実機出力を測定した値ではない。
- MAP1/MAP2の選択は、`+0x15` の下位2 bitだけではなく、同フィールドが0より大きいかどうかも別bitとして符号化される。
- そのため、`+0x15=0` はRhythm Part無効、`+0x15=1` はMAP1有効、`+0x15=2` はMAP2有効という2要素の表現になる。

### 47.5 値域外データの扱いと限界

- upstreamは `+0x13` を `& 0x01`、`+0x14` を `& 0x03`、`+0x15` のMap値を `& 0x03` でマスクする。これらの値について、変換前の範囲検証やエラー返却は行わない。
- `+0x15` の有効フラグは下位2 bitではなく元のbyte全体に対する `> 0` 判定である。そのため、値3以上の入力は、公式仕様で定義されたOFF/MAP1/MAP2以外の状態を生成し得る。
- 例として `+0x15=4` はMap選択bitが0になる一方、有効フラグは1になる。これは正常値0..2の意味から外れた符号化であり、MAP1/MAP2/OFFのいずれかとして解釈できるとは限らない。
- `+0x14=3` も公式表の値域00..02から外れるが、コード上は下位2 bitをそのまま出力する。
- したがって、コードが値をマスクして出力することと、その値がGSD形式として有効であることは区別する必要がある。

### 47.6 確認済み事項・未解決事項

- **確認済み:** Roland公式SC-55 Owner's Manualは、`40 1n 13` をMono/Poly Mode（00=Mono、01=Poly）と定義する。
- **確認済み:** 同マニュアルは、`40 1n 14` をAssign Mode（00=Single、01=Limited-Multi、02=Full-Multi）と定義する。
- **確認済み:** 同マニュアルは、`40 1n 15` をUse for Rhythm Part（00=OFF、01=MAP1、02=MAP2）と定義する。
- **確認済み:** upstreamはGSD `+0x13`、`+0x14`、`+0x15` をそれぞれ対応するbit領域へ変換する。
- **確認済み:** ValleyBell実装のbyte構築式は、upstreamのnibble 10・11を結合した値とbit単位で一致する。
- **確認済み:** 正常値の範囲外に対する明示的な検証は、対象コード上では確認できない。
- **未解決:** GSDの一次仕様書で、これら3フィールドのoffset・bit定義・予約値が直接記載されている資料。
- **未解決:** 実ユーザー作成GSDで各Mode値がどの程度使用されているか。Section 44のTEST.GSDは合成fixtureのため、実利用頻度の根拠にはしない。
- **未解決:** 値域外のGSDデータをRecomposer本体がどう扱うか。変換コードのマスク動作だけから、RecomposerやGS音源の受理・解釈を推定しない。

### 47.7 参照資料

- Roland SC-55 Owner's Manual, Part Parameters `40 1n 13`～`40 1n 15`: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland SC-55ST Owner's Manual, Part Parameter `40 1x 15` and simultaneous MAP1/MAP2 use: https://cdn.roland.com/assets/media/pdf/SC-55ST_OM.pdf
- upstream pinned `rcm_ctrl_converter.js`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js
- ValleyBell/MidiConverters pinned `rcp2mid.c`: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/rcp2mid.c

### 47.8 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 48. GSD Part BlockのPitch・Level・Pan・Velocity・Key Range属性

### 48.1 Roland公式GS Part Parameterとの対応

Roland公式SC-55 Owner's ManualのPart Parameter表は、GSD Part Blockの次のフィールドと対応するGSパラメータを定義している。

| GSD offset | GS Address | Parameter | 公式仕様 |
|---:|---|---|---|
| `+0x16` | `40 1n 16` | PITCH KEY SHIFT | `0x28..0x58`、-24..+24 semitones、`0x40`=0 |
| `+0x17` / `+0x18` | `40 1n 17` / `18#` | PITCH OFFSET FINE | 2-byte parameter、-12.0..+12.0 Hz、default `08 00`。nibblized data |
| `+0x19` | `40 1n 19` | PART LEVEL | `0x00..0x7F`、0..127、CC#7相当 |
| `+0x1A` | `40 1n 1A` | VELOCITY SENSE DEPTH | `0x00..0x7F`、0..127 |
| `+0x1B` | `40 1n 1B` | VELOCITY SENSE OFFSET | `0x00..0x7F`、0..127 |
| `+0x1C` | `40 1n 1C` | PART PANPOT | `0x00..0x7F`。Random / -63 Left..+63 Right、`0x40`=Center |
| `+0x1D` | `40 1n 1D` | KEY RANGE LOW | `0x00..0x7F`、C-1..G9 |
| `+0x1E` | `40 1n 1E` | KEY RANGE HIGH | `0x00..0x7F`、C-1..G9 |

- `n` はGS Block番号で、Part 10のみBlock 0となる（Section 46）。
- SC-55の公式表ではPitch Key Shiftの中立値は`0x40`、Part Levelの初期値は`0x40`、Panpotの中央値も`0x40`。
- Pitch Offset Fineは通常のRPN Fine Tuningとは異なり、Hz単位の固定周波数オフセットである。Rolandは同一音程を複数Partで鳴らした際のCeleste効果の例を説明している。
- Key RangeはPartが発音するノート番号の下限・上限で、ノート番号0..127をC-1..G9に対応させる。

### 48.2 upstreamの変換

upstream pinned `rcm_ctrl_converter.js` の `makeSysExsForPatch()` は、次の順でnibble列へ変換する。

```js
nibbles.push(
  ...nibblize(bytes[0x16]),
  bytes[0x17] & 0x0f,
  bytes[0x18] & 0x0f
);

// Part Level, Part Panpot, Velocity Sense Depth,
// Velocity Sense Offset, Key Range Low, Key Range High
nibbles.push(
  ...nibblize(bytes[0x19]),
  ...nibblize(bytes[0x1c]),
  ...nibblize(bytes[0x1a]),
  ...nibblize(bytes[0x1b]),
  ...nibblize(bytes[0x1d]),
  ...nibblize(bytes[0x1e])
);
```

- `+0x16` は1 byteを上位・下位nibbleへ分ける。
- `+0x17` と `+0x18` は、それぞれの下位4 bitを順番にnibble列へ置く。上位4 bitは使わない。
- `+0x19`、`+0x1C`、`+0x1A`、`+0x1B`、`+0x1D`、`+0x1E` は各1 byteを上位・下位nibbleへ分ける。
- 出力順はGS Part Parameterの並びに合わせてLevel→Panpot→Velocity Depth→Velocity Offset→Key Range Low→Key Range Highとなる。GSDファイル内のoffset順とは異なる部分がある。
- nibble列は後段でGS Bulk Dumpの2 packetに分割される。

### 48.3 ValleyBell実装とのbyte単位の照合

ValleyBell/MidiConverters pinned `rcp2mid.c` の `GsdPartParam2BulkDump()` は、対応するGSデータbyteを次のように構成する。

```c
partMem[0x06] = partData[0x16];  // Pitch Key Shift
partMem[0x07] = ((partData[0x17] & 0x0F) << 4) |
                ((partData[0x18] & 0x0F) << 0); // Pitch Offset Fine
partMem[0x08] = partData[0x19];  // Part Level
partMem[0x09] = partData[0x1C];  // Part Panpot
partMem[0x0A] = partData[0x1B];  // Velocity Sense Offset
partMem[0x0B] = partData[0x1A];  // Velocity Sense Depth
partMem[0x0C] = partData[0x1D];  // Key Range Low
partMem[0x0D] = partData[0x1E];  // Key Range High
```

比較結果：

- `+0x16`：upstreamのnibblizeとValleyBellの直接コピー後のnibble化は同じbyteを生成する。
- `+0x17/+0x18`：upstreamの2 nibble `(+0x17 & 0x0F), (+0x18 & 0x0F)` を結合すると、ValleyBellの `((+0x17 & 0x0F)<<4) | (+0x18 & 0x0F)` と一致する。
- `+0x19`、`+0x1A`、`+0x1B`、`+0x1C`、`+0x1D`、`+0x1E`：各byteをそのままGSデータへ渡す点で一致する。upstreamはnibble化し、ValleyBellはbyte列を作ってから全体をnibble化する。
- LevelとPanpotの出力順、Velocity Sense OffsetとDepthの出力順はGSD offset順とは異なるが、両実装は同じGSパラメータ順に並べ替えている。

### 48.4 値域・表現上の注意

- `+0x16` のGS値は`0x28..0x58`で、`0x40`が0 semitone。GSD値をGSへ渡す際に加減算している処理は、upstream/ValleyBellの該当変換箇所にはない。
- `+0x17/+0x18` はGS側でnibblized dataと明記された2-byteパラメータに対応する。コード上は各入力byteの下位4 bitだけを使い、1 byte分の2 nibbleを作る。ここでのGSD 2 fieldの生値がGS側の表示値やHzへどう対応するかは、単純な符号付き整数として扱わず、nibble表現として区別する。
- `+0x19)、`+0x1A)、`+0x1B)、`+0x1C)、`+0x1D)、`+0x1E` は、コード上は入力byteをそのまま出力データへ使う。GS公式仕様の通常値域は7-bit（00..7F）。
- 対象コードはこれらの値に対して7-bit範囲の明示的な検証を行わない。入力が`0x80`以上の場合、upstreamのnibblizeは8-bit値を2 nibbleへ分解するため、GS側の通常値域外入力を正常値として保証するものではない。
- PanpotのRandom表現について、公式表はRandomと通常のLeft..Right範囲を区別する。単純に全値を左右の線形panとして解釈しない。
- Key Range LowがHighを超える場合のGS音源の挙動は、今回参照したパラメータ表と変換コードだけでは確定しない。

### 48.5 確認済み事項・未解決事項

- **確認済み:** Roland公式SC-55 Owner's Manualは`+0x16`相当をPitch Key Shift、`+0x17`相当を2-byte nibblized Pitch Offset Fineとして定義する。
- **確認済み:** 同マニュアルはPart Level、Velocity Sense Depth/Offset、Part Panpot、Key Range Low/HighのGSアドレス・値域を定義する。
- **確認済み:** upstreamは各GSDフィールドをGSパラメータ順にnibble化し、Pitch Offset Fineは2つの下位nibbleを使う。
- **確認済み:** ValleyBellのbyte構築式は、upstreamのnibble列を結合した値と一致する。
- **確認済み:** upstreamとValleyBellは、Level/Panpot/Velocity/Key Rangeの並び替えを同じGSパラメータ順で行う。
- **未解決:** GSDの正式仕様書で、`+0x17/+0x18` の個々のnibbleの意味と、GSD編集画面での値表現を直接確認できる資料。
- **未解決:** GSD実データにおけるPanpot Random値の格納形式。公式GS側のRandom表記とGSD入力byteの具体的な対応を示す実例が必要。
- **未解決:** 値域外のPart Level/Panpot/Velocity/Key Rangeや、Low > Highの入力をRecomposer本体・実機がどう扱うか。
- **未解決:** これらの値がGlosa側でどのように保持・出力されるかの完全な比較。今回のSectionは上流とValleyBellのGSD→GS変換の一致確認が中心で、Glosa製品コードの変更・実行比較は行っていない。

### 48.6 参照資料

- Roland SC-55 Owner's Manual, MIDI Implementation, Patch Parameters: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland SC-55MKII Owner's Manual, Part Parameters `40 1x 16`～`40 1x 1E`: https://cdn.roland.com/assets/media/pdf/SC-55MKII_OM.pdf
- Roland SC-88ST Owner's Manual, Pitch Offset Fine and Part Parameter table: https://cdn.roland.com/assets/media/pdf/SC-88ST_OM.pdf
- upstream pinned `rcm_ctrl_converter.js`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js
- ValleyBell/MidiConverters pinned `rcp2mid.c`: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/rcp2mid.c

### 48.7 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 49. GSD Part BlockのCC1/CC2・Effect Send・Tone Modify・Scale Tuning

### 49.1 Roland公式SC-55 GS Part Parameterとの対応

Roland公式SC-55 Owner's ManualのPart Parameter表は、次の設定を定義している。

| GSD offset | GS Part Parameter | 内容 | SC-55公式値域・意味 |
|---:|---|---|---|
| `+0x1F` | `40 1n 1F` | CC1 Controller Number | `00..7F`（0..127）、default `10` |
| `+0x20` | `40 1n 20` | CC2 Controller Number | `00..7F`（0..127）、default `11` |
| `+0x21` | `40 1n 21` | Chorus Send Depth | `00..7F`（0..127）、CC#93 / `Bn 5D vv` |
| `+0x22` | `40 1n 22` | Reverb Send Depth | `00..7F`（0..127）、CC#91 / `Bn 5B vv` |
| `+0x23`..`+0x2A` | `40 1n 30`..`37` | Tone Modify 1..8 | `0E..72`、-50..+50、default `40` |
| `+0x2B`..`+0x36` | `40 1n 40`..`4B` | Scale Tuning C..B | `00..7F`、-64..+63 cents、default `40` |

- `n` はGS Block番号（Section 46）。
- Chorus Send DepthはMIDI CC#93、Reverb Send DepthはCC#91と同等の値を使う。
- Tone Modifyの中立値は`0x40`。公式表の値域`0x0E..0x72`は、`0x40`を中心に-50..+50に対応する。
- Tone Modify 1..8の内容は、順にVibrato Rate、Vibrato Depth、TVF Cutoff Frequency、TVF Resonance、TVA Envelope Attack、TVA Envelope Decay、TVA Envelope Release、Vibrato Delay。
- Scale TuningはCからBまでの12音それぞれに対するcent単位の調整で、`0x40`が0 cent。
- SC-55 Owner's ManualではCC1/CC2 Controller Numberのdefault欄はそれぞれ`10`/`11`（表記上のhex値）である。別機種SC-55STの資料ではController Numberの上限が`0x5F`とされる資料も見つかったが、SC-55本体の公式表は`0x7F`であり、機種差を混同しない。

### 49.2 upstreamのnibble列とGSD field順

upstream pinned `rcm_ctrl_converter.js` の `makeSysExsForPatch()` は、対象データを次の順序でGS Bulk Dump用nibble列へ配置する。

1. `bytes[0x21..0x2A]`：Chorus Send Depth、Reverb Send Depth、Tone Modify 1..8の10 bytes。
2. nibble 4個のゼロ：GS Bulk Dump内の予約領域2 bytes。
3. `bytes[0x2B..0x36]`：Scale Tuning C..Bの12 bytes。
4. `bytes[0x1F..0x20]`：CC1/CC2 Controller Numberの2 bytes。

実装上は、最初の10 bytesとScale Tuning 12 bytes、CC1/CC2 2 bytesをそれぞれ `nibblize(...)` し、予約領域に `0,0,0,0` を挿入する。

このため、GSDファイル上でCC1/CC2がTone ModifyやScale Tuningより前にあることは、GS Bulk Dump上でも同じ順で並ぶことを意味しない。upstreamはGS Bulk Dumpのデータ配置順へ明示的に並べ替えている。

### 49.3 ValleyBell実装とのbyte単位の照合

ValleyBell/MidiConverters pinned `rcp2mid.c` の `GsdPartParam2BulkDump()` は、次のようにGS Partデータを構成する。

- `partMem[0x0E..0x17]` ← `partData[0x21..0x2A]`：Effect Send 2項目とTone Modify 8項目。
- `partMem[0x18]`、`partMem[0x19]` ← `0x00`：予約領域。
- `partMem[0x1A..0x25]` ← `partData[0x2B..0x36]`：Scale Tuning C..B。
- `partMem[0x26]` ← `partData[0x1F]`：CC1 Controller Number。
- `partMem[0x27]` ← `partData[0x20]`：CC2 Controller Number。

ValleyBellは最後に`Bytes2NibblesHL(0x70, bulkData, partMem)`を実行する。対象のPartデータ長は`0x70` bytes（112 bytes）で、upstreamの224 nibblesと同じデータ量である。

upstreamのnibble列を2個ずつ結合したbyte列と、ValleyBellの`partMem`は、今回の対象範囲について次の点で一致する。

- Effect Send/Tone Modify 10 bytesの入力範囲・出力順が一致。
- 予約領域2 bytesがゼロで一致。
- Scale Tuning 12 bytesの入力範囲・出力順が一致。
- CC1/CC2を最後の2 bytesへ移動する点が一致。
- どちらも各フィールドを独自の数値変換なしにGS Bulk Dumpのbyte/nibble表現へ移す。

### 49.4 Tone ModifyのGS NRPN対応

Roland公式SC-55 Owner's ManualはTone Modify各項目に対応するNRPN操作も示す。

| Tone Modify | 機能 | NRPN MSB/LSB・Data Entry |
|---|---|---|
| 1 | Vibrato Rate | `01/08`、CC#6で値 |
| 2 | Vibrato Depth | `01/09`、CC#6で値 |
| 3 | TVF Cutoff Frequency | `01/20`、CC#6で値 |
| 4 | TVF Resonance | `01/21`、CC#6で値 |
| 5 | TVA Envelope Attack | `01/63`、CC#6で値 |
| 6 | TVA Envelope Decay | `01/64`、CC#6で値 |
| 7 | TVA Envelope Release | `01/65`、CC#6で値 |
| 8 | Vibrato Delay | `01/0A`、CC#6で値 |

NRPNはCC#99（MSB）・CC#98（LSB）で選択し、CC#6（Data Entry MSB）で値を送る。公式表の記法`Bn 63 01 62 xx 06 vv`は、このNRPN選択とData Entryの並びを示している。

- ここでのNRPN値はGS Tone Modifyを操作するための意味上の対応であり、GSDからSMFへNRPNイベントを生成しているという意味ではない。
- upstream/ValleyBellのこの変換箇所は、GSD値をGS Bulk DumpのPartデータ領域へ格納する処理である。

### 49.5 値域・機種差・未検証入力

- SC-55公式表ではCC1/CC2 Controller Numberは`0x00..0x7F`。SC-55STの別資料に見られる`0x00..0x5F`という範囲をSC-55へそのまま適用しない。
- Chorus/Reverb Send DepthとScale Tuningは公式表上`0x00..0x7F`。
- Tone Modifyは公式表上`0x0E..0x72`。それ以外の値が機器上でどのように扱われるかは、今回の資料だけでは確定しない。
- upstream/ValleyBellの対象変換箇所は、これらの値域を検証・クランプせず、入力byteをnibble化またはbyteとしてBulk Dumpへ渡す。
- したがって、変換コードが値を出力することと、範囲外値がGS音源で有効な設定として受理されることは別である。
- Scale Tuningの各音の値は同一のcent単位で表されるが、GSD実ファイルにおける非平均律設定の使用例・頻度は未確認。
- CC1/CC2はController Numberの指定であり、CC1/CC2という名称だけから固定のMIDI CC番号を意味すると解釈しない。GSDの値が割り当て先の番号を指定する。

### 49.6 確認済み事項・未解決事項

- **確認済み:** Roland公式SC-55 Owner's ManualはCC1/CC2、Chorus/Reverb Send Depth、Tone Modify 1..8、Scale Tuning C..Bのパラメータ名・値域・意味を記載する。
- **確認済み:** Tone Modify 1..8の機能と各NRPN選択値を公式表で照合した。
- **確認済み:** upstreamはGSD `+0x21..+0x2A`、予約ゼロ領域、`+0x2B..+0x36`、`+0x1F..+0x20`の順にnibble列へ並べ替える。
- **確認済み:** ValleyBellも同じ入力フィールドを同じGS Bulk Dump byte位置へ配置し、予約領域をゼロにする。
- **確認済み:** upstreamの224 nibblesとValleyBellの112 bytesは同じデータ量で、対象範囲のbyte配置が一致する。
- **未解決:** GSD一次仕様書で、これらのoffset定義とController Numberの許容範囲を直接確認できる資料。
- **未解決:** SC-55とSC-55ST等の機種間でCC1/CC2 Controller Numberの許容値が異なる理由・対象機種差の完全な整理。
- **未解決:** 実ユーザー作成GSDにおけるScale TuningやTone Modifyの使用例と値の分布。
- **未解決:** 範囲外値がRecomposer本体・各GS音源でどう扱われるか。
- **未解決:** Glosa側のGSD Partデータ取り込み・保持・SMF出力との詳細比較。Section 49は上流とValleyBellの制御データ変換の一致確認を中心とし、Glosa製品コードの変更・実行比較は行っていない。

### 49.7 参照資料

- Roland SC-55 Owner's Manual, Part Parameter table: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland SC-55ST Owner's Manual, Part Parameter table（機種差の参考）: https://cdn.roland.com/assets/media/pdf/SC-55ST_OM.pdf
- upstream pinned `rcm_ctrl_converter.js`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js
- ValleyBell/MidiConverters pinned `rcp2mid.c`: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/rcp2mid.c

### 49.8 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 50. GSD Part BlockのDestination Controllers（+0x37..+0x78）

### 50.1 GSD側の6組の配置

GSD Part Blockの`+0x37`から6組のDestination Controllerデータが連続する。各組は11 bytesで、次の範囲を占める。

| 組 | GSD開始offset | GSD終端offset（含む） | upstream/ValleyBellの識別 |
|---:|---:|---:|---|
| 0 | `+0x37` | `+0x41` | MOD |
| 1 | `+0x42` | `+0x4C` | BEND |
| 2 | `+0x4D` | `+0x57` | CAf / CAT |
| 3 | `+0x58` | `+0x62` | PAf / PAT |
| 4 | `+0x63` | `+0x6D` | CC1 |
| 5 | `+0x6E` | `+0x78` | CC2 |

各組の11 bytesは、SC-55のPatch Parameter表にある対応Controller Functionの11項目と並びが一致する。

### 50.2 Roland公式SC-55 Patch Parameterとの対応

Roland公式SC-55 Owner's ManualのPatch Parameter表では、Controller Functionごとに11個の制御先パラメータが定義される。

| Controller Function | GSアドレス範囲 | 11項目の意味（共通順） |
|---|---|---|
| MOD | `40 1n 00..0A` | Modulationによる音色制御 |
| BEND | `40 1n 10..1A` | Pitch Bendによる音色制御 |
| CAT | `40 2n 20..2A` | Channel Aftertouchによる音色制御 |
| PAT | `40 2n 30..3A` | Polyphonic Aftertouchによる音色制御 |
| CC1 | `40 2n 40..4A` | CC1 Controller Numberで指定されたCCによる音色制御 |
| CC2 | `40 2n 50..5A` | CC2 Controller Numberで指定されたCCによる音色制御 |

各組の11項目は同じ順序である。

| 項目index | 機能 | 値域・単位（SC-55公式表） |
|---:|---|---|
| 0 | Pitch Control | `28..58`、-24..+24 semitones |
| 1 | TVF Cutoff Control | `00..7F`、-9600..+9600 cents |
| 2 | Amplitude Control | `00..7F`、-100.0..+100.0% |
| 3 | LFO1 Rate Control | `00..7F`、-10.0..+10.0 Hz |
| 4 | LFO1 Pitch Depth | `00..7F`、0..600 cents |
| 5 | LFO1 TVF Depth | `00..7F`、0..2400 cents |
| 6 | LFO1 TVA Depth | `00..7F`、0..100.0% |
| 7 | LFO2 Rate Control | `00..7F`、-10.0..+10.0 Hz |
| 8 | LFO2 Pitch Depth | `00..7F`、0..600 cents |
| 9 | LFO2 TVF Depth | `00..7F`、0..2400 cents |
| 10 | LFO2 TVA Depth | `00..7F`、0..100.0% |

注意点：

- Roland公式表ではMOD/BENDは`40 1n`、CAT/PAT/CC1/CC2は`40 2n`のアドレス帯に配置される。
- `n`はPart Block番号ではなく、公式表の定義に従うGS Block番号。PartとBlockの対応はSection 46を参照。
- CC1/CC2の入力Controller NumberはPart Parameter `40 1n 1F`/`20`で指定される（Section 49）。ここでのCC1/CC2 Destination Controller群は、その入力値をどの音色パラメータへ反映するかを定義する側である。
- CATはChannel Aftertouch、PATはPolyphonic Aftertouchを表す。ValleyBellのコメント表記CAf/PAfは同じ入力種別を指すものとして対応づけた。

### 50.3 11-byte GSD組から12-byte GS Bulk Dump領域への変換

upstream pinned `rcm_ctrl_converter.js` は、6組を次の処理でGS Bulk Dump用nibble列へ変換する。

- ループ回数：6
- GSD source index：`0x37 + i * 11`
- GSDから読む長さ：11 bytes
- 各組の出力：12 bytes相当（24 nibbles）
- sourceの先頭3 bytesをnibble化
- 4 byte目に補完値を挿入
- sourceの残り8 bytesをnibble化

補完値は次のとおり。

| 組 | 入力 | 4 byte目の補完値 |
|---|---|---:|
| MOD | Modulation | `0x00` |
| BEND | Pitch Bend | `0x00` |
| CAT | Channel Aftertouch | `0x40` |
| PAT | Polyphonic Aftertouch | `0x40` |
| CC1 | CC1 | `0x00` |
| CC2 | CC2 | `0x00` |

6組の出力は`6 × 12 = 72` bytes相当、すなわち144 nibbles。Section 49で確認した前段40 bytes相当（80 nibbles）と合わせて、Partデータ全体は112 bytes／224 nibblesになる。upstreamは224 nibblesを128 nibblesずつ2 packetに分けて送信する。

### 50.4 ValleyBell実装との比較

ValleyBell/MidiConverters pinned `rcp2mid.c` の`GsdPartParam2BulkDump()`は、次の計算で同じ配置を行う。

- source：`srcPos = 0x37 + curCtrl * 0x0B`
- destination：`dstPos = 0x28 + curCtrl * 0x0C`
- source先頭3 bytes → destination先頭3 bytes
- destination offset `+0x03`に補完値
- source残り8 bytes → destination offset `+0x04..+0x0B`

補完値は`curCtrl == 2 || curCtrl == 3`の場合のみ`0x40`、それ以外は`0x00`。この条件はupstreamの`(i === 2 || i === 3) ? 0x40 : 0x00`と一致する。

ValleyBellはコメントに`verified with Recomposer 3.0 PC-98`と記載している。これは補完値の挿入方法についての実機系統での検証根拠として重要だが、コメントだけでは検証に用いたGSDファイル、機種・ROMバージョン、観測方法、各補完値の意味までは再現できない。

### 50.5 補完byteの解釈と限界

- **確認済み:** GSDは各Controller Functionについて11 bytesを保持し、upstream/ValleyBellは各組を12 bytes相当のBulk Dump領域へ展開する。
- **確認済み:** 追加byteの値はMOD/BEND/CC1/CC2が`0x00`、CAT/PATが`0x40`で両実装一致。
- **確認済み:** Roland公式SC-55 Patch Parameter表には各Controller Functionにつき11個の制御先項目があり、上記の機能順と対応する。
- **推定:** 12-byte単位のBulk Dump配置に含まれる追加位置は、公式個別Parameter表の11項目には直接現れないレイアウト上の追加slotと考えられる。ただし、Roland公式表はこのslotを「reserved」等と明記していないため、意味を確定しない。
- **未解決:** CAT/PATだけ補完値が`0x40`となる理由。ValleyBellのRecomposer 3.0 PC-98検証コメントはあるが、値の意味・内部動作は未確認。
- **未解決:** GSD一次仕様書による6組の11-byte構造、Bulk Dump側12-byte stride、補完値の明示的な定義。
- **未解決:** 実ユーザー作成GSDにおける6組の設定分布、範囲外値の扱い、SC-55以外のGS機種での互換性。
- **未実施:** Glosa側の実装との完全比較、実ファイルを使った変換結果比較、テスト実行。今回も製品ソース・テストコードは変更していない。

### 50.6 参照資料

- Roland SC-55 Owner's Manual, MIDI Implementation / Patch Parameters, 特に`40 1n 00..1A`、`40 2n 20..5A`: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- upstream pinned `rcm_ctrl_converter.js`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js
- ValleyBell/MidiConverters pinned `rcp2mid.c`: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/rcp2mid.c

### 50.7 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 51. GSD Part Block末尾+0x79のVoice Reserve

### 51.1 GSDフィールドとGS側Voice Reserve

各GSD Part Blockは`0x7A` bytesで、最後の`+0x79`がVoice Reserve値として使用される。16 Part分のブロック先頭は`0x36 + i * 0x7A`なので、ファイル内のVoice Reserve byte位置は`0x36 + i * 0x7A + 0x79`となる。

Roland公式SC-55 Owner's ManualはPartial Reserveを、同時発音可能なPartial数が上限を超えた場合にPartごとの最低確保数を設定する機能と説明する。

- SC-55の最大同時発音数は24 notes/partials。
- 1音色が2 partialsを使用する場合、同時に鳴らせるnote数は12になる場合がある。
- Partial ReserveはPartごとに最低確保するPartial数を指定する。
- SC-55では全PartのPartial Reserve合計を24以下にする必要がある。
- 公式MIDI実装表の例では、24-voice音源の合計上限を`0x17`（23 decimal）と記載する。本文では24 partialsが上限と説明されているため、表の例示値は「全体上限の一つ手前まで設定した場合」と解釈し、値域そのものと合計制約を区別する。

SC-55mkIIでは名称がVoice Reserveとなり、最大同時発音数28 voices、各PartのVoice Reserve値域`0x00..0x1C`、全Partの合計上限28と説明される。同マニュアルは他GS機種との互換性のため、合計24以下を推奨している。

したがって、SC-55のPartial ReserveとSC-55mkIIのVoice Reserveは、世代によって用語と音源上限が異なるものの、Partごとに最低発音リソースを確保する同系統の機能である。GSDはSC-55用コントロールデータとして扱われるため、SC-55の24-partial制約を基準に解釈するのが適切。

### 51.2 GSDブロック順からGS Part順への並べ替え

upstream pinned `rcm_ctrl_converter.js` は、GSDファイルからVoice Reserve値を16個抽出し、GS System Exclusiveの`40 01 10`へ16 bytesとして送る。

抽出offsetの配列は次のとおり。

`[0x04F9, 0x00AF, 0x0129, 0x01A3, 0x021D, 0x0297, 0x0311, 0x038B, 0x0405, 0x047F, 0x0573, 0x05ED, 0x0667, 0x06E1, 0x075B, 0x07D5]`

これはGSD Part Blockの`+0x79`を単純なファイル順に並べたものではない。GS側のPart順に合わせて、Part10（GSD block index 9）を先頭に移し、その後Part1..9、Part11..16と並べる。

| GS出力index | GS Part | GS Block | GSD Part Block index | GSD内Voice Reserve offset |
|---:|---:|---:|---:|---:|
| 0 | 10 | 0 | 9 | `0x04F9` |
| 1 | 1 | 1 | 0 | `0x00AF` |
| 2 | 2 | 2 | 1 | `0x0129` |
| 3 | 3 | 3 | 2 | `0x01A3` |
| 4 | 4 | 4 | 3 | `0x021D` |
| 5 | 5 | 5 | 4 | `0x0297` |
| 6 | 6 | 6 | 5 | `0x0311` |
| 7 | 7 | 7 | 6 | `0x038B` |
| 8 | 8 | 8 | 7 | `0x0405` |
| 9 | 9 | 9 | 8 | `0x047F` |
| 10 | 11 | A | 10 | `0x0573` |
| 11 | 12 | B | 11 | `0x05ED` |
| 12 | 13 | C | 12 | `0x0667` |
| 13 | 14 | D | 13 | `0x06E1` |
| 14 | 15 | E | 14 | `0x075B` |
| 15 | 16 | F | 15 | `0x07D5` |

この並びは、Section 46で確認したGS Block番号とPart番号の対応（Part10→Block0、Part1→Block1、…、Part9→Block9、Part11→BlockA、…）と一致する。

### 51.3 ValleyBell実装との照合

ValleyBell/MidiConverters pinned `rcp2mid.c` の`Gsd2MidTrk()`は、次の`PART2CHN`配列を使用する。

`{0x09,0x00,0x01,0x02,0x03,0x04,0x05,0x06,0x07,0x08,0x0A,0x0B,0x0C,0x0D,0x0E,0x0F}`

各出力indexについて、`gsdInf->partParams[PART2CHN[curChn] * 0x7A + 0x79]`を読み、16-byte配列`voiceRes`へ格納する。その後`WriteRolandSyxData(..., 0x400110, 0x10, voiceRes, ...)`で、GS address`40 01 10`から16 bytesを送信する。

upstreamの抽出offset配列とValleyBellの`PART2CHN`は、Part順・GSDブロック順とも完全に一致する。

### 51.4 値域・合計制約・機種差

- SC-55公式資料はPartial Reserveの合計を24以下とする。
- SC-55mkII公式資料はVoice Reserveの各値域を`00..1C`、合計を28以下とする。さらにGS互換性のため合計24以下を推奨する。
- upstream/ValleyBellのGSD変換処理は、各Partの`+0x79`を値変換せず、そのまま16-byte GSデータへコピーする。
- 対象処理は各値の個別範囲や全Part合計を検証・クランプしない。したがって、範囲外値や合計超過値を含むGSDは変換データとして出力され得るが、SC-55で有効な設定として受理されることを保証しない。
- GSDはSC-55 control fileとして導入されるため、SC-55mkIIの28-voice上限をGSD側の妥当性基準に流用しない。mkIIマニュアル自身も互換性のため24以下を推奨している。
- SC-55の公式MIDI実装表とSC-55mkIIの表ではVoice/Partial Reserveのアドレス表記に世代差・表記差があるが、upstreamとValleyBellは16-byte配列を`40 01 10`から送信する。SC-55mkIIの表では`40 01 10..1F`がPart10、Part1..9、Part11..16の順で明示される。

### 51.5 確認済み事項・未解決事項

- **確認済み:** GSD Part Blockの`+0x79`がVoice/Partial Reserveとして抽出される。
- **確認済み:** GSD Part Blockは`0x7A` bytes strideで16個並び、Voice Reserveは各blockの最終byte。
- **確認済み:** upstreamはPart10、Part1..9、Part11..16の順に16値を並べ、GS address`40 01 10`から送信する。
- **確認済み:** ValleyBellも`PART2CHN`配列を使い、同じ順序・同じoffsetから16値を抽出する。
- **確認済み:** SC-55 Partial Reserveは合計24以下、SC-55mkII Voice Reserveは合計28以下。mkIIはGS互換性のため24以下を推奨する。
- **未解決:** GSD一次仕様書で`+0x79`の名前・値域・合計制約を直接確認できる資料。
- **未解決:** 実ユーザー作成GSDにおけるVoice Reserveの設定分布、合計超過・範囲外データの実例。
- **未解決:** SC-55以外のGS機種へGSDのVoice Reserveを送った場合の具体的な互換性。
- **未実施:** Glosa製品コードとの実データ比較、テスト実行。今回も製品ソース・テストコードは変更していない。

### 51.6 参照資料

- Roland SC-55 Owner's Manual, Partial Reserve explanation and MIDI Implementation, Patch Parameters: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland SC-55mkII Owner's Manual, Voice Reserve explanation and Patch Parameters: https://cdn.roland.com/assets/media/pdf/SC-55MKII_OM.pdf
- upstream pinned `rcm_ctrl_converter.js`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js
- ValleyBell/MidiConverters pinned `rcp2mid.c`: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/rcp2mid.c

### 51.7 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 52. GSD Part Block全体のフィールド対応表と実装カバレッジ

### 52.1 目的と対象範囲

Section 45～51で個別に調査したGSD Part Blockのフィールドを、Block全体（1個あたり`0x7A` bytes）として統合する。対象は固定upstream commit `e7970973908ae2e49a64754a61fb1c395279f586` の `rcm_ctrl_converter.js` と、固定ValleyBell commit `af54e53696698c2f49f205fc9ed9068f1a82306d` の `rcp2mid.c`。Roland SC-55公式MIDI ImplementationのGS Part Parameter定義と照合する。

GSD全体ではPart Block領域は`0x0036`から始まり、16個の`0x7A` byte Blockが連続する。終端は`0x0036 + 16 * 0x7A = 0x07D6`。この後にDrum Setup領域が続く（Section 31）。

### 52.2 GSD Part Blockの全体フィールドマップ

| GSD offset | 長さ | フィールド／役割 | upstream変換 | 状態・注意点 |
|---|---:|---|---|---|
| `+0x00` | 1 | Tone Number: Bank MSB | 先頭nibble列へ2 nibble化 | ValleyBellもBank MSBとしてbyteをコピー。 |
| `+0x01` | 1 | Tone Number: Program / Tone Number | 先頭nibble列へ2 nibble化 | ValleyBellもtone numberとしてbyteをコピー。 |
| `+0x02` | 1 | Rx Channel | GS Part ParameterのRx Channel位置へnibble化 | 0..16の意味・Block番号との区別はSection 46。 |
| `+0x03..+0x0A` | 8 | Receive Switch群の前半 | bit0を抽出し、GS Bulk Dump内のReceive Switch byte 1へbit-pack | 順序はPitch Bend、Channel Pressure、Program Change、Control Change、Poly Pressure、Note Message、RPN、NRPN。 |
| `+0x0B..+0x12` | 8 | Receive Switch群の後半 | bit0を抽出し、GS Bulk Dump内のReceive Switch byte 2へbit-pack | 順序はModulation、Volume、Panpot、Expression、Hold 1、Portamento、Sostenuto、Soft Pedal。 |
| `+0x13` | 1 | Mono/Poly Mode | bit0をMode nibbleへ格納 | GS側00=Mono、01=Poly。 |
| `+0x14` | 1 | Assign Mode | 下位2 bitをMode nibbleへ格納 | GS側00=Single、01=Limited-Multi、02=Full-Multi。 |
| `+0x15` | 1 | Use For Rhythm Part | 下位2 bitと非ゼロ判定をMode nibbleへ格納 | GS側00=OFF、01=MAP1、02=MAP2。3以上の扱いは未確定。 |
| `+0x16` | 1 | Pitch Key Shift | 2 nibble化 | SC-55 GS値域0x28..0x58、0x40が中立。 |
| `+0x17..+0x18` | 2 | Pitch Offset Fine | 各byteの下位nibbleを順に格納 | GS側の2 nibble値を構成。標準MIDI RPN Fine Tuningと同一視しない。 |
| `+0x19` | 1 | Part Level | 2 nibble化 | GS Part Level。 |
| `+0x1A` | 1 | Velocity Sense Depth | 2 nibble化 | GS側出力順ではVelocity Sense Offsetより後。 |
| `+0x1B` | 1 | Velocity Sense Offset | 2 nibble化 | GS側出力順ではVelocity Sense Depthより前。 |
| `+0x1C` | 1 | Part Panpot | 2 nibble化 | Random表現を含むPan値の解釈に注意。 |
| `+0x1D` | 1 | Key Range Low | 2 nibble化 | Low > High時の機器挙動は未確認。 |
| `+0x1E` | 1 | Key Range High | 2 nibble化 |  |
| `+0x1F` | 1 | CC1 Controller Number | 2 nibble化し、Part Bulk Dump末尾側へ配置 |  |
| `+0x20` | 1 | CC2 Controller Number | 2 nibble化し、Part Bulk Dump末尾側へ配置 |  |
| `+0x21` | 1 | Chorus Send Depth | Tone Modify群と連続して2 nibble化 | GS出力順ではReverb Send Depthより先。 |
| `+0x22` | 1 | Reverb Send Depth | Tone Modify群と連続して2 nibble化 |  |
| `+0x23..+0x2A` | 8 | Tone Modify 1..8 | 8 byteを順に2 nibble化 | NRPN割当てはSection 49。 |
| `+0x2B..+0x36` | 12 | Scale Tuning C..B | 12 byteを順に2 nibble化 | 1音ごとのcent値。 |
| `+0x37..+0x41` | 11 | MOD Destination Controller | 11 byteを12 byteへ拡張してnibble化 | 挿入byteは`0x00`。 |
| `+0x42..+0x4C` | 11 | BEND Destination Controller | 同上 | 挿入byteは`0x00`。 |
| `+0x4D..+0x57` | 11 | CAT (Channel Aftertouch) Destination Controller | 同上 | 挿入byteは`0x40`。 |
| `+0x58..+0x62` | 11 | PAT (Polyphonic Aftertouch) Destination Controller | 同上 | 挿入byteは`0x40`。 |
| `+0x63..+0x6D` | 11 | CC1 Destination Controller | 同上 | 挿入byteは`0x00`。 |
| `+0x6E..+0x78` | 11 | CC2 Destination Controller | 同上 | 挿入byteは`0x00`。 |
| `+0x79` | 1 | Voice / Partial Reserve | Part順をGS順に並べ替え、16 byteをまとめて送信 | Section 51。個別値・合計の妥当性検証は行わない。 |

この表のReceive Switch 16項目のうち、前半8項目は`+0x03..+0x0A`、後半8項目は`+0x0B..+0x12`に保存される。upstreamのGS Bulk Dump出力順は、GSDの連続byte順をそのまま使わず、次のoffset配列でbitを並べ替える。

`[0x0A, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x12, 0x11, 0x10, 0x0F, 0x0E, 0x0D, 0x0C, 0x0B, 0x09]`

### 52.3 GS Part Bulk Dump内の80-byte共通部と72-byte Destination Controller部

upstreamの`makeSysExsForPatch(bytes,...)`は、GSD Part Blockから合計224 nibblesを構成する。2 nibblesが1 byteなので、GS Bulk Dump上では112 bytesとなる。

| GS Bulk Dump nibble範囲 | 長さ（nibbles） | GSD入力 | 内容 |
|---|---:|---|---|
| 0..3 | 4 | `+0x00..+0x01` | Bank MSB / Tone Number |
| 4..7 | 4 | `+0x03..+0x12` | 16 Receive Switch bit |
| 8..9 | 2 | `+0x02` | Rx Channel |
| 10..11 | 2 | `+0x13..+0x15` | Mono/Poly、Assign Mode、Rhythm Part |
| 12..15 | 4 | `+0x16..+0x18` | Pitch Key Shift / Pitch Offset Fine |
| 16..27 | 12 | `+0x19, +0x1C, +0x1A, +0x1B, +0x1D, +0x1E` | Level、Pan、Velocity Depth/Offset、Key Range Low/High |
| 28..47 | 20 | `+0x21..+0x2A` | Chorus/Reverb Send、Tone Modify 1..8 |
| 48..51 | 4 | 固定値 | Zero（2 bytes） |
| 52..75 | 24 | `+0x2B..+0x36` | Scale Tuning C..B |
| 76..79 | 4 | `+0x1F..+0x20` | CC1 / CC2 Controller Number |
| 80..223 | 144 | `+0x37..+0x78` | 6組のDestination Controller。各11-byte入力を12-byte出力へ拡張 |

先頭80 nibbles（40 bytes）はPart共通Parameterに相当し、残り144 nibbles（72 bytes）はDestination Controller領域に相当する。upstreamは224 nibblesを128 nibblesずつ2 packetに分割し、各PartのGS Patch Parameter Bulk Dumpへ送る。2 packet目はmiddle addressを1増やす。

各GSD Part Block index `i` の出力先GS Block番号は、`[1,2,3,4,5,6,7,8,9,0,10,11,12,13,14,15][i]`。従ってGSD Block 0はGS Part 1/Block 1へ、GSD Block 9はGS Part 10/Block 0へ対応する。これはVoice Reserve配列のように入力データ自体を並べ替えるのではなく、Patch Parameterの出力アドレスにGS Block番号を使う方式である。

### 52.4 upstreamとValleyBellの実装照合

固定upstreamと固定ValleyBell sourceを比較した結果、Part Blockの主要変換は同じ構造である。

- `+0x00` Bank MSB、`+0x01` Tone Number、`+0x02` Rx Channelを同じGS Bulk Dump位置へ配置する。
- Receive Switchは同じ16 offset群を2 byteへbit-packする。ValleyBellは`+0x03..+0x0A`を最初のbyte、`+0x0B..+0x12`を次のbyteへまとめる。
- `+0x13..+0x15`のMode bit構成は同じ。
- `+0x16..+0x1E`のKey Shift、Fine Offset、Level、Pan、Velocity、Key Rangeの配置と並びは同じ。
- `+0x21..+0x2A`を出力し、CC1/CC2（`+0x1F..+0x20`）をBulk Dump内の後方位置へ移す。
- `+0x2B..+0x36` Scale Tuningを同じ順に配置する。
- 6組のDestination Controllerを各11-byte入力から12-byte出力へ拡張し、CAT/PATの補完byteを`0x40`、その他を`0x00`とする。
- 最終的に112-byteのPart Bulk Dumpデータをnibble化し、2 packetに分ける。

ValleyBell側の`GsdPartParam2BulkDump()`は112-byte相当の`partMem[0x70]`を作り、`Bytes2NibblesHL(0x70,...)`でnibble列にする。upstream側は同じフィールド順を224 nibbleとして直接構築する。実装形式は異なるが、各入力fieldの配置・bit抽出・補完byte・総データ長は一致する。

### 52.5 GSD Part Blockのカバレッジと未解決領域

| 範囲 | Section | 調査状態 |
|---|---:|---|
| `+0x00..+0x02` | 43、46、52 | Tone Number、Rx Channelを確認済み。 |
| `+0x03..+0x12` | 27、52 | Receive Switch 16項目とupstream/ValleyBellのbit-pack順を確認済み。 |
| `+0x13..+0x15` | 45、47、52 | Mono/Poly、Assign Mode、Use For Rhythm Partを公式GS Parameterと照合済み。 |
| `+0x16..+0x1E` | 48、52 | Key Shift、Fine Offset、Level、Pan、Velocity、Key Rangeを照合済み。 |
| `+0x1F..+0x36` | 49、52 | CC1/CC2、Effect Send、Tone Modify、Scale Tuningを照合済み。 |
| `+0x37..+0x78` | 50、52 | 6組のDestination Controllerと補完byteを照合済み。 |
| `+0x79` | 51、52 | Voice Reserveを照合済み。 |

このカバレッジ表は、upstreamとValleyBellが変換に参照するPart Block内の全byte範囲を網羅する。今回のコード確認では、`+0x00..+0x79`に変換対象として未調査の穴は見つからなかった。ただし「全byteが正式仕様上定義済み」という意味ではない。特にCAT/PATの補完byte、範囲外値、Panpot Random表現、Key Range Low/Highの逆転、Receive SwitchのGSD一次仕様書上のfield定義は、引き続き一次資料による確定が必要。

また、Part Block外の未解決領域は残る。Drum Setupの物理83 record目（note 109）とupstreamが変換する82 recordとの差、Drum Setup stride内gap、`0x0A6E` Master Tune領域、GSD一次仕様書および実ユーザーGSDの不足は、Part Blockの全体表だけでは解消しない。

### 52.6 Glosaとの同期レビュー上の位置づけ

Section 27で確認した通り、今回のGlosa RCP/G36変換経路には、RCP Headerが参照する外部GSD/GSD2を読み込んでGS初期化SysExへ展開する処理が見当たらない。従って、このPart Blockの112-byte Patch Parameter Bulk Dump変換を、Glosaの既存RCP/G36変換処理とfield単位で直接比較できる同等機能は、現時点で確認できていない。

これは、GlosaのRCP/G36イベント変換における通常のPart設定やイベント出力が存在しないという意味ではない。比較対象は、外部GSD/GSD2 sidecarから68 SysExを生成するupstream control-file conversion経路に限定する。今後の同期判断では、まず「Glosaに同等のsidecar機能がないこと」を機能差として記録し、個々のGSD field変換を既存Glosa実装の単純な値差として扱わない。

### 52.7 確認済み事項・未解決事項

- **確認済み:** GSD Part Blockは`0x7A` bytes、16個で`0x0036..0x07D5`を占め、終端は`0x07D6`。
- **確認済み:** upstreamは`+0x00..+0x79`の全範囲をPatch ParameterまたはVoice Reserve変換で参照する。未参照byte gapはPart Block内には見つからない。
- **確認済み:** Part Patch Parameterは224 nibbles（112 bytes）で、2 packetに分割される。
- **確認済み:** upstreamとValleyBellは主要field配置、Receive Switch bit順、Destination Controller補完値、Part出力先Block対応で一致する。
- **確認済み:** Part Blockの全field群はSections 43、45～51で個別調査済みであり、本節で全体表へ統合した。
- **未解決:** GSDの正式な一次byte-level specification。RolandのGS Parameter仕様は音源側の受信先を定義するもので、GSD保存ファイルのfield layoutそのものを規定しない。
- **未解決:** CAT/PAT Destination Controllerに`0x40`を補完する歴史的・形式的理由。ValleyBellにはRecomposer 3.0 PC-98で確認したとのコメントがあるが、根拠となるfixtureや記録は未取得。
- **未解決:** Receive Switch 16項目のGSD一次仕様書での正式なoffset・値域、範囲外byteの扱い。
- **未解決:** 実ユーザーGSDにおける各fieldの実値分布と、実機での範囲外値受信挙動。
- **未解決:** Drum Setup末尾record、stride gap、追加Master Tune領域の意味（Part Block外）。
- **未実施:** GlosaにGSD/GSD2 sidecar機能を実装する作業、製品ソース・テスト変更、テスト実行。今回も研究Markdown以外は変更していない。

### 52.8 参照資料

- Roland SC-55 Owner's Manual, MIDI Implementation / Patch Parameters: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- Roland SC-55 Owner's Manual, Partial Reserve and Part Parameter descriptions: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- upstream pinned `rcm_ctrl_converter.js`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js
- ValleyBell pinned `rcp2mid.c`: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/rcp2mid.c
- Prior detailed investigations: Sections 43、45、46、47、48、49、50、51 of this document.

### 52.9 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 53. GSD Receive Switch 16項目の対応順にupstreamとValleyBellの差を確認

### 53.1 公式SC-55側の16項目

Roland SC-55公式Owner's ManualのGS Patch Parameter表では、Part Block番号`n`に対するReceive Switchが次のアドレスに定義される。

| GS address | Receive Switch | 公式値域 |
|---|---|---|
| `40 1n 03` | Rx. Pitch Bend | `00..01` |
| `40 1n 04` | Rx. Channel Pressure (CAf) | `00..01` |
| `40 1n 05` | Rx. Program Change | `00..01` |
| `40 1n 06` | Rx. Control Change | `00..01` |
| `40 1n 07` | Rx. Poly Pressure (PAf) | `00..01` |
| `40 1n 08` | Rx. Note Message | `00..01` |
| `40 1n 09` | Rx. RPN | `00..01` |
| `40 1n 0A` | Rx. NRPN | `00..01` |
| `40 1n 0B` | Rx. Modulation | `00..01` |
| `40 1n 0C` | Rx. Volume | `00..01` |
| `40 1n 0D` | Rx. Panpot | `00..01` |
| `40 1n 0E` | Rx. Expression | `00..01` |
| `40 1n 0F` | Rx. Hold 1 | `00..01` |
| `40 1n 10` | Rx. Portamento | `00..01` |
| `40 1n 11` | Rx. Sostenuto | `00..01` |
| `40 1n 12` | Rx. Soft | `00..01` |

公式表の注記では、`n`はMIDI channel numberではなくGS Block number（0..F）である。Part 10はBlock 0、Part 1..9はBlock 1..9、Part 11..16はBlock A..F。これはSection 46、52のPart/Block対応と一致する。

### 53.2 upstreamのGSD offset順

固定upstreamの`makeSysExsForPatch()`は次の配列を使用する。

`[0x0A, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x12, 0x11, 0x10, 0x0F, 0x0E, 0x0D, 0x0C, 0x0B, 0x09]`

各offsetのbit0を抽出し、GSアドレス`0x03`から`0x12`の順に配置する。従ってupstreamが想定するGSD offset→GS Parameterの対応は以下。

| GS address | GS Receive Switch | upstream GSD offset |
|---|---|---|
| `03` | Pitch Bend | `+0x0A` |
| `04` | Channel Pressure | `+0x03` |
| `05` | Program Change | `+0x04` |
| `06` | Control Change | `+0x05` |
| `07` | Poly Pressure | `+0x06` |
| `08` | Note Message | `+0x07` |
| `09` | RPN | `+0x08` |
| `0A` | NRPN | `+0x12` |
| `0B` | Modulation | `+0x11` |
| `0C` | Volume | `+0x10` |
| `0D` | Panpot | `+0x0F` |
| `0E` | Expression | `+0x0E` |
| `0F` | Hold 1 | `+0x0D` |
| `10` | Portamento | `+0x0C` |
| `11` | Sostenuto | `+0x0B` |
| `12` | Soft | `+0x09` |

### 53.3 ValleyBellのGSD offset順

固定ValleyBellの`GsdPartParam2BulkDump()`は、最初のReceive Switch byteを`partData[0x03]..partData[0x0A]`、次のbyteを`partData[0x0B]..partData[0x12]`の順で作る。各source byteのbit0を、出力byteのbit7からbit0へ順に格納する。

従ってValleyBellの対応は次の通り。

| GS address | GS Receive Switch | ValleyBell GSD offset |
|---|---|---|
| `03` | Pitch Bend | `+0x03` |
| `04` | Channel Pressure | `+0x04` |
| `05` | Program Change | `+0x05` |
| `06` | Control Change | `+0x06` |
| `07` | Poly Pressure | `+0x07` |
| `08` | Note Message | `+0x08` |
| `09` | RPN | `+0x09` |
| `0A` | NRPN | `+0x0A` |
| `0B` | Modulation | `+0x0B` |
| `0C` | Volume | `+0x0C` |
| `0D` | Panpot | `+0x0D` |
| `0E` | Expression | `+0x0E` |
| `0F` | Hold 1 | `+0x0F` |
| `10` | Portamento | `+0x10` |
| `11` | Sostenuto | `+0x11` |
| `12` | Soft | `+0x12` |

### 53.4 差分の性質

- **確認済み:** upstreamは非連続・並べ替え済みのGSD offset配列を使う。
- **確認済み:** ValleyBellは`+0x03..+0x12`を連続順にGS Receive Switchの`0x03..0x12`へ割り当てる。
- **確認済み:** 両者のbit packing自体は、各flagのbit0をGS出力byteのbit7からbit0へ配置する点で共通する。相違はsource offsetの選択・並び順。
- **確認済み:** Section 52.4の「Receive Switch bit順も一致する」という記述は誤り。Section 52.4および52.5の該当記述を本Section 53の差分表で訂正する。Section 52.4のValleyBellに関する「前半8項目／後半8項目をまとめる」という説明は、ValleyBellコードの処理を述べたものであり、upstreamと同じ意味順であることを示さない。
- **推測に留まる:** upstream配列はGSD内部の格納順がGSの受信スイッチ順と異なることを意図している可能性がある。ただし、GSDの一次byte-level仕様書または実ファイルを照合していないため、その配列が正しい保存形式対応かは未確定。
- **推測に留まる:** ValleyBellはRecomposer 3.0 PC-98での検証コメントを他のDestination Controller補完値に残しているが、Receive Switchの連続offset対応自体に同様の検証記録は今回確認できていない。従ってコメントをこの差の正しさの証明に転用しない。

### 53.5 影響と未解決事項

同一のGSD Part Blockを両実装へ入力すると、Receive Switchの各bitが異なるGS Patch Parameterへ送られる可能性がある。たとえばGSD `+0x0A`だけがONの場合、upstreamはPitch Bend受信をONにする一方、ValleyBellはGS address `0x0A`（NRPN）へそのbitを置く。逆にGSD `+0x03`だけがONの場合、upstreamはChannel Pressure、ValleyBellはPitch Bendへ割り当てる。

この差を解消するために必要な証拠は次の通り。

1. Recomposerが生成した真正GSDで、`+0x03..+0x12`の各flagとRecomposer UI上のReceive Switch設定を対応づける。
2. 既知の設定値を持つGSDをRecomposerまたはSC-55へ読み込ませ、該当GS Patch Parameterの読み戻し／受信動作と照合する。
3. GSD形式の一次仕様書または信頼できる独立実装でoffset順を確認する。

現時点では、upstreamとValleyBellのどちらが正しいかを断定しない。合成TEST.GSD（Section 44）はテスト用生成データであり、実ユーザー設定の分布・意味を裏付ける資料として扱わない。Glosaに同等のGSD sidecar変換機能が確認できていない点はSection 52.6の通りであり、今回の差を既存Glosaの単純な実装バグとは分類しない。

### 53.6 参照資料

- Roland SC-55 Owner's Manual, MIDI Implementation, Patch Parameters, printed pages 78–79 (GS Block mapping and Receive Switch addresses `40 1n 03..12`): https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- upstream pinned `rcm_ctrl_converter.js`: https://github.com/shingo45endo/rcm2smf/blob/e7970973908ae2e49a64754a61fb1c395279f586/rcm_ctrl_converter.js
- ValleyBell pinned `rcp2mid.c`: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/rcp2mid.c
- Official manual web extraction: `turn476877view0`, lines 3963–3968 and 4006–4024.

### 53.7 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 54. JMPlayer独立実装との照合：Drum Map 83音、Voice Reserve配置、追加Tuning

### 54.1 調査対象と証拠レベル

JMPlayerの固定commit `da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b` にある次の資料・実装を、pinned upstreamおよびValleyBellと照合した。

- `docs/formats/en/rcp.md`
- `rcpfilehandler.cpp`

このcommitのリポジトリツリーには、説明に出てくる`3DAYS.GSD`、`BAMBOO.GSD`、対応する参照MIDIそのものは含まれていない。従って、32/32 byte-identicalという結果は、JMPlayerの文書・コードに記載された検証報告として扱い、この調査で同じfixtureを再実行した結果とは区別する。

### 54.2 Drum Mapの83レコードは、JMPlayer実装で明示的に採用されている

JMPlayerの`rcpfilehandler.cpp`は次の固定値を使用する。

- Map 1 base: `0x07D6`
- Map 2 base: `0x0922`
- 1 noteあたり4 bytes
- `k < 83`で83レコードを走査
- `n = 27 + k`でMIDI note indexへ配置

従って対象はnote 27..109。第83レコードはnote 109であり、upstream/ValleyBellが読み飛ばす各Setup末尾4 bytesを4 parameter列へ取り込む実装となる。

JMPlayer文書は、2曲の参照MIDIに対して16 Drum Map blocksずつ、計32 blocksをGSDから再構築し、byte-identicalだったと報告する。これはSection 41で記録したJMPlayerの独立調査結果と一致する。今回、ソースコードでも83回ループとnote 27+kへの格納を直接確認した。

一方、ValleyBellの固定`RCPFormat.txt`は「82 drum notes (notes 27..108), 4 bytes each, use of the 83th entry is unknown」と記述し、upstream/ValleyBellの変換コードは82回だけ処理する。よって実装・資料間の差は明確である。

**評価:** note 109を含む83レコード解釈は、JMPlayerの参照MIDI照合報告と実装によって有力になった。ただし、参照fixtureが当該commitのリポジトリ内に存在しないため、独立再現は未実施。upstream側が82回で止める理由も依然不明。note 109が全てのRecomposer GSDで常に有効か、特定バージョン・編集ソフトに限るかは未確定。

### 54.3 Part Blockの通常field位置は、JMPlayerの別base表記と絶対offsetで整合する

JMPlayerはPart block baseを`0x0035`、strideを`0x7A`とし、block内を次のように説明する。

- `f[0x00]`: Voice Reserve
- `f[0x01]`: Tone Bank
- `f[0x02]`: Tone Number
- `f[0x03]`: Receive Channel
- `f[0x16]`: Rhythm Part
- `f[0x17]`: Key Shift
- `f[0x1A]`: Level
- `f[0x1D]`: Panpot

一方、upstream/ValleyBellはPart Parameter本体のbaseを`0x0036`として、Bank MSBを`+0x00`、Tone Numberを`+0x01`、Rx Channelを`+0x02`、Rhythm Partを`+0x15`、Key Shiftを`+0x16`、Levelを`+0x19`、Panpotを`+0x1C`としている。

Voice Reserve以外の主要fieldは絶対offsetに直すと一致する。例：

| field | JMPlayer表記 | 絶対offset | upstream/ValleyBell表記 | 絶対offset |
|---|---|---:|---|---:|
| Tone Bank | base `0x35` + `0x01` | `0x36` | base `0x36` + `0x00` | `0x36` |
| Tone Number | base `0x35` + `0x02` | `0x37` | base `0x36` + `0x01` | `0x37` |
| Rx Channel | base `0x35` + `0x03` | `0x38` | base `0x36` + `0x02` | `0x38` |
| Rhythm Part | base `0x35` + `0x16` | `0x4B` | base `0x36` + `0x15` | `0x4B` |
| Key Shift | base `0x35` + `0x17` | `0x4C` | base `0x36` + `0x16` | `0x4C` |
| Part Level | base `0x35` + `0x1A` | `0x4F` | base `0x36` + `0x19` | `0x4F` |
| Part Panpot | base `0x35` + `0x1D` | `0x52` | base `0x36` + `0x1C` | `0x52` |

したがって、JMPlayerのbase表記が1 byte小さいことだけを根拠に、Part Block本体の通常field位置が異なるとは言えない。通常fieldの絶対offsetは一致する。

### 54.4 Voice Reserveの読み出し位置には独立実装間の不一致がある

JMPlayerのコードはVoice Reserveについて、`at = 0x0035 + i * 0x7A`から16 bytesを読み、配列index 0と10をswapして`40 01 10`へ出力する。

一方、upstream/ValleyBellはPart Parameter本体base`0x0036`から各Blockの`+0x79`を読み、GS Part順に並べ替える。Section 51で記録したupstreamの参照absolute offsetsは次の通り。

`[0x04F9, 0x00AF, 0x0129, 0x01A3, 0x021D, 0x0297, 0x0311, 0x038B, 0x0405, 0x047F, 0x0573, 0x05ED, 0x0667, 0x06E1, 0x075B, 0x07D5]`

JMPlayerの読み出しoffset列は、swap前に次の通り。

`[0x0035, 0x00AF, 0x0129, 0x01A3, 0x021D, 0x0297, 0x0311, 0x038B, 0x0405, 0x047F, 0x04F9, 0x0573, 0x05ED, 0x0667, 0x06E1, 0x075B]`

index 0と10をswapした後は次の通り。

`[0x04F9, 0x00AF, 0x0129, 0x01A3, 0x021D, 0x0297, 0x0311, 0x038B, 0x0405, 0x047F, 0x0035, 0x0573, 0x05ED, 0x0667, 0x06E1, 0x075B]`

upstream/ValleyBellの列と比較すると、index 0..9は一致するが、index 10..15は一致しない。JMPlayerは`0x0035`をindex 10へ置き、upstream/ValleyBellは`0x0573`を置く。また、JMPlayer列は最後の`0x07D5`を含まない。

これはSection 51で「upstreamとValleyBellが同じ」と確認したこととは矛盾しない。両者は相互に一致するが、JMPlayerの独立実装は異なる読み出し位置・並べ替えを採用している。

JMPlayer文書は、Voice Reserveについてoffset`0x00`とindex 0/10 swapを、2曲の参照MIDIおよび候補offset総当たりから導いたと説明する。さらに3DAYS.GSDではPart blockの順序とMIDI channelが単純一致せず、block 1と9が互いのchannelを設定する例を挙げる。これらは独立検証の主張として重要だが、当該GSD/MID fixtureはcommitのtreeに含まれず、この調査では再現していない。

**暫定評価:** Voice Reserveはupstream/ValleyBellの一致だけでは正しさを確定できない。JMPlayerの実装と参照MIDI照合報告は、少なくとも再調査が必要な反証材料である。どちらが正しいかは保留する。特に`0x0035`と`0x07D5`のどちらがGS Part 11/16等のVoice Reserve値なのか、GSDの実ファイルと参照MIDIの同一データで再確認が必要。

### 54.5 GSD末尾の追加Master Fine/Coarse Tuningは形式資料に定義がある

ValleyBell固定commitの`RCPFormat.txt`は、GSD末尾を次のように定義している。

| Absolute offset | Length | 記載field | 資料記載の値 |
|---|---:|---|---|
| `0x0A6E` | 2 | Master Fine Tuning | Little Endian word。hex `0x2000`がneutral、`0x0000`が1 semitone down、`0x3FFF`が1 semitone up |
| `0x0A70` | 1 | Master Coarse Tuning | `0x40` default、`0x3F`が1 semitone down、`0x41`が1 semitone up |

これにより、Section 35等で「`0x0A6E`付近がFine/Coarse Tuningかもしれない」としていた仮説は、ValleyBellの形式資料上のfield定義として確認できた。以前の「意味が全く不明」という状態から一段進んだ。

ただし、これはGS側の通常のSystem Master Tune SysEx（GSD offset`0x20..0x23`から作られる`40 00 00`の4-byte data）と別のGSD領域である。ValleyBellは`masterTune` pointerを`0x0A6E`へ設定するが、出力コードでは未使用。upstreamも`0x0A6E`をSysEx化せず、コメントで「Recomposer 3.0はadditional Master Tuning settingsのSysExを送らないようだ」としている。従って「GSDファイルにfieldが存在すること」と「Recomposer 3.0の通常変換で実際に送信されること」は別である。

**未解決:** 追加Fine/Coarse TuningがRecomposer内部でどのような操作・互換目的に使われたか、どのバージョンで値が保存されるか、通常のMaster Tune fieldとの優先関係、MIDI出力で送らない設計理由は未確定。

### 54.6 Drum Setupの公式GS仕様との関係

Roland公式SC-55 MIDI ImplementationはDrum Setup Parameterのnote numberを`00..7F`（0..127）と定義し、Drum Map Bulk Dumpでは各parameterが128 values、nibble化後`0x200` MIDI dataとして2 packetに分割されると記載する。

また、公式parameter tableにはPlay Key、Level、Assign Group Number、Panpot、Reverb Depth、Chorus Depth、Rx Note Off、Rx Note Onの8項目がある。upstream/ValleyBellのGSD converterはこのうちLevel、Panpot、Reverb、Chorusの4項目のみを出力する（Sections 34、36）。JMPlayerもGSDにある4 columnsを出力する。

この公式note rangeはnote 109を含む83-record解釈と矛盾しない。ただし、GS側が128 note addressを持つことだけで、GSDの83rd recordの意味が証明されるわけではない。note 27..109というGSD固有範囲の根拠は、依然として独立実装と参照MIDI比較にある。

### 54.7 確認済み事項・未解決事項

- **確認済み:** ValleyBell `RCPFormat.txt`はGSD Drum Setupを2組、各`0x14C` bytesとし、82 notes 27..108と未知の83rd entryを明記する。
- **確認済み:** JMPlayer固定commitのコードは各Mapを83レコード読み、note 27..109へ配置する。
- **有力な独立検証報告:** JMPlayerは2曲の参照MIDIに対してDrum Map 32 blocksをbyte-identicalに再構築したと説明する。ただしfixtureは当該commit treeに含まれず、今回再実行していない。
- **確認済み:** JMPlayerとupstream/ValleyBellのPart Block通常fieldは、base表記を絶対offsetへ変換すると一致する。
- **確認済み:** JMPlayerのVoice Reserve読み出し位置・順序は、upstream/ValleyBellと異なる。index10以降に差があり、JMPlayerは`0x0035`を使用、upstream/ValleyBellは末尾`0x07D5`まで読む。
- **未解決:** Voice Reserveに関してJMPlayerの参照MIDI照合報告とupstream/ValleyBellの実装差を、同じ実GSD/参照MIDIで独立再現すること。
- **確認済み（ValleyBell形式資料）:** `0x0A6E..0x0A70`は追加Master Fine/Coarse Tuning fieldとして記載される。
- **確認済み:** upstream/ValleyBellは追加Master Fine/Coarse Tuningを通常変換のSysEx出力へ含めていない。
- **未解決:** 追加Tuning fieldの保存・使用条件、通常Master Tuneとの関係、非出力の理由。
- **未実施:** GSD実fixtureの再構築検証、Glosaソース・テスト変更、テスト実行。

### 54.8 参照資料

- Roland SC-55 Owner's Manual, MIDI Implementation, Drum Setup Parameters / Bulk Dump, printed pp.82–83: https://cdn.roland.com/assets/media/pdf/SC-55_OM.pdf
- ValleyBell pinned `RCPFormat.txt`: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/RCPFormat.txt
- ValleyBell pinned `rcp2mid.c`: https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/rcp2mid.c
- JMPlayer pinned format document: https://github.com/jihodaya/jmplayer/blob/da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b/docs/formats/en/rcp.md
- JMPlayer pinned implementation: https://github.com/jihodaya/jmplayer/blob/da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b/rcpfilehandler.cpp
- Roland SC-55 official MIDI Implementation extraction: `turn137394view0`, lines 4149–4165 and 4225–4253.

### 54.9 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。


## 55. Voice Reserve の追加実装を調査：独立した裏付けかを評価

### 55.1 追加で確認した実装

Section 54 の Voice Reserve 不一致について、GitHub 上で追加実装を検索し、固定 commit のコードを確認した。

| 実装 | 固定 commit / ファイル | 読み出し |
|---|---|---|
| QB64-Phoenix-Edition | [3949bdf](https://github.com/QB64-Phoenix-Edition/QB64pe/blob/3949bdf5b9cadf7ffff4d44949a5fe3012fc1e99/internal/c/parts/audio/extras/libmidi/Recomposer/GDSFile.cpp) | `partParams[Part2Channel[i] * 0x7A + 0x79]` |
| stuerp/libmidi | [de7cc57](https://github.com/stuerp/libmidi/blob/de7cc57fee8b572d83f3d8a456240c4814c76e7a/src/RCP/GSDFile.cpp) | `partParams[Part2Channel[i] * 0x7A + 0x79]` |
| rcp2mid-web-public | [f46758e](https://github.com/ruliciamisaki/rcp2mid-web-public/blob/f46758ebcb2c1767a2a71b637b068d7980b2ab3a/js/rcp2mid.js) | `gsd.partParams[PART2CHN[ch] * 0x7A + 0x79]` |
| ValleyBell | [af54e53](https://github.com/ValleyBell/MidiConverters/blob/af54e53696698c2f49f205fc9ed9068f1a82306d/rcp2mid.c) | `partParams[PART2CHN[curChn] * 0x7A + 0x79]` |

各実装は同じ Part2Channel 配列（`[9,0,1,2,3,4,5,6,7,8,10,11,12,13,14,15]`）と、Part block 内の `+0x79` を使う。QB64-Phoenix-Edition と stuerp/libmidi は同じ変換コード構造・コメントを持ち、rcp2mid-web-public も ValleyBell と同じ配列・式を使っている。

### 55.2 証拠としての評価

- **確認済み:** ValleyBell以外の複数リポジトリでも、Part2Channel による並べ替えと `+0x79` 読み出しが採用されている。
- **確認済み:** これらの実装は同じ式・配列を共有しているため、独立にGSD実データを解析した複数の証拠とは数えられない。
- **暫定評価:** 実装の普及・派生状況を示す資料にはなるが、JMPlayerの `+0x00` と index 0/10 swap の方式を否定する独立証拠にはならない。由来・コード共有関係が完全に追跡できていないため、直接の派生関係も断定しない。
- **確認済み:** JMPlayer固定 commit のコードは `0x0035 + i * 0x7A` の `+0x00` を読み、index 0 と10をswapする。JMPlayer文書は2曲の参照MIDとの照合結果として説明している。
- **未確認:** JMPlayerの参照GSD/MID fixtureは当該固定 commit のリポジトリ内で確認できず、今回同じ比較を再実行できていない。

### 55.3 現時点の結論と次の検証

Voice Reserve の正誤は引き続き保留する。現時点の証拠は「ValleyBell系の実装群が同じ方式を採用する」ことと「JMPlayerが異なる方式を2曲の参照MIDに照合したと報告する」ことの対立であり、実装数の多数決では解決できない。

次に必要なのは、同一の真正GSDと同じ曲の参照MIDを用い、次の候補を実際の SysEx byte 列と照合すること。

1. ValleyBell系：Part2Channel の順序で各Partの `+0x79` を読む。
2. JMPlayer系：各blockの `+0x00` を読み、index 0/10 をswapする。

比較対象のGSD/MIDの同一性・出所を記録し、各候補が生成する `40 01 10` の16 byte dataを参照MIDと照合する。別曲・別GSDの結果を混ぜない。

### 55.4 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行・実GSD比較なし。


## 56. Voice Reserve照合fixtureの所在調査とMDPlayer実装の追加確認

### 56.1 JMPlayer文書が挙げる参照データ名

JMPlayer固定commit `da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b` の `rcpfilehandler.cpp` と `docs/formats/en/rcp.md` を再確認した。

- JMPlayerはVoice Reserveのoffset/orderを、`BAMBOO.RCP` と `3DAYS.RCP` に対応する参照MIDの16 part分のSysExと照合したと説明する。
- 文書は `3DAYS.GSD` のblock 1と9が互いのMIDI channelを設定する例を挙げる。
- Voice Reserveについては、両曲で候補offset・順序を試し、`+0x00` とindex 0/10 swapだけが一致したと主張する。
- `rcp_compare.py` は入力RCPの隣に同名の `.MID` がある前提で比較する説明になっている。

**確認済み:** JMPlayerが照合対象として説明する曲名は `BAMBOO` と `3DAYS`。  
**未確認:** 今回のGitHubコード検索では、該当する `.GSD` / `.RCP` / 参照 `.MID` の実ファイルを発見できなかった。検索結果に出ないことは、リポジトリや配布物に存在しない証明ではない。

### 56.2 MDPlayerのVoice Reserve実装

MDPlayer固定commit `4ba7a195a784dd6e96a404f32bfc8809e7ddfdad` の `MDPlayer/MDPlayerx64/Driver/RCP/RCS.cs` を確認した。

同ファイルは `40 01 10` の16-byte dataを、GSD bufferの次の絶対offsetから直接構築している。

```
[0x04F9, 0x00AF, 0x0129, 0x01A3,
 0x021D, 0x0297, 0x0311, 0x038B,
 0x0405, 0x047F, 0x0573, 0x05ED,
 0x0667, 0x06E1, 0x075B, 0x07D5]
```

これはSection 51/54で記録したValleyBell方式の絶対offset列と完全一致する。コメントもGS channel順（10, 1..9, 11..16）を示す。

**証拠評価:** MDPlayerはJMPlayerとは別の公開実装で、Voice Reserveの読み出し結果はValleyBell方式と一致する。ただし、このコードが実GSD/参照MIDを独立に解析して導かれたか、ValleyBell等を参照したかは今回確認できていない。従って独立した実データ検証とは数えず、「同じoffset列を採用する追加実装」として扱う。

### 56.3 fixture探索の現状

GitHubコード検索で `BAMBOO.RCP`、`BAMBOO.GSD`、`3DAYS.RCP`、`3DAYS.GSD`、`BAMBOO.MID`、`3DAYS.MID` を検索した。

- JMPlayerのソース・文書には曲名への言及がある。
- `BAMBOO.MID` はJMPlayerのコメント中に現れるが、検索で実データファイルは確認できなかった。
- `3DAYS.MID` の検索結果には無関係な同名ファイルも含まれ、JMPlayerが照合した参照データと同一である根拠はない。
- 対象ファイルのハッシュ、配布元、同一曲のRCP/GSD/MID三点セットは未取得。

したがって、現時点ではVoice Reserveの2方式を同一fixtureで比較できない。ファイル名だけで同一性を判断しない。

### 56.4 現時点の結論と次の手順

- **確認済み:** MDPlayerの絶対offset列はValleyBell方式と一致する。
- **確認済み:** JMPlayerは `BAMBOO` / `3DAYS` の参照MIDとの照合を根拠として別方式を主張する。
- **未確認:** MDPlayerの独立検証の有無、およびJMPlayerが使った参照fixtureの所在・出所。
- **未解決:** Voice Reserveの正しいoffset/order。実データで照合するまで保留する。

次は、JMPlayerが使用した `BAMBOO` または `3DAYS` の真正なRCP/GSD/参照MIDを入手し、ファイルの出所とSHA-256を記録したうえで、両方式が生成する `40 01 10` の16-byte dataを比較する。fixtureが見つからない場合は、別の出所が明確なRCP/GSD/MID一式を探す。

### 56.5 参照資料

- JMPlayer pinned implementation: https://github.com/jihodaya/jmplayer/blob/da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b/rcpfilehandler.cpp
- JMPlayer pinned format notes: https://github.com/jihodaya/jmplayer/blob/da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b/docs/formats/en/rcp.md
- JMPlayer comparison script: https://github.com/jihodaya/jmplayer/blob/da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b/tests/rcp_compare.py
- MDPlayer pinned implementation: https://github.com/kuma4649/MDPlayer/blob/4ba7a195a784dd6e96a404f32bfc8809e7ddfdad/MDPlayer/MDPlayerx64/Driver/RCP/RCS.cs

### 56.6 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行・実GSD比較なし。

## 57. S-MU2000-private-data内のR36/RCPからVoice Reserve実データ候補を確認

### 57.1 リポジトリ全体のfixture所在

対象リポジトリ [S-MU2000-private-data](https://github.com/pikachu364/S-MU2000-private-data) の `main` と `analysis/recomposer95-disasm` をGit tree recursiveで確認した。

- `.GSD` ファイルは両branchのtree内で見つからなかった。
- JMPlayer文書が挙げる `BAMBOO` / `3DAYS` のファイル名も見つからなかった。
- `G36_DATA` には4つの `.G36`、`R36_DATA` には4つの `.R36`、`RCP_DATA` には複数の `.RCP` がある。
- 各データには `rcm2smf` と `valleybell` の変換済みMIDIが置かれているものがある。

**このリポジトリにはJMPlayerの照合fixtureそのものは確認できなかったが、R36/RCPファイル内にVoice Reserveに対応する実データ候補が存在する。**

### 57.2 RUSTY_GS.R36：16-byteのGS Part Reserveデータを直接確認

対象:
- [RUSTY_GS.R36](https://github.com/pikachu364/S-MU2000-private-data/blob/main/R36_DATA/RUSTY_GS/RUSTY_GS.R36) — blob SHA `e6252a7fecdcd378c05d7c6ed1f522d5b2cb331c`
- [rcm2smf/RUSTY_GS.mid](https://github.com/pikachu364/S-MU2000-private-data/blob/main/R36_DATA/RUSTY_GS/rcm2smf/RUSTY_GS.mid) — blob SHA `0bcb02e5da1c68dcc4153a241f701d95d026de1b`

R36 headerのUser Exclusive slot 2（現行RcpConverterの配置式 `0x406 + 48 * slot + 24` による絶対offset `0x4C6`）に、次の24-byte列がある。

~~~text
41 10 42 12 40 01 10
04 02 03 03 02 02 02 02 02 02 00 00 00 00 00 00
17
~~~

先頭7 bytesはGS DT1のdevice/model/address、続く16 bytesがPart Reserve data、末尾 `17` がchecksum。Track 0の相対offset `0x60` には `92 30 00 00` があり、User Exclusive slot 2を参照するイベントになっている。

変換済みMIDIのtrack 1にはコメント `Voice R.` と同tickのGS SysExがあり、16-byte dataは上記slot 2の内容と一致する。つまり、**この値は古い変換済みMIDIだけに依存せず、元のR36ファイルのUser Exclusive領域から直接確認できる。**

16-byte data:
~~~text
04 02 03 03 02 02 02 02 02 02 00 00 00 00 00 00
~~~

### 57.3 MIND55.R36：VOICE RESEVEコメントと16個の連続parameter値

対象:
- [MIND55.R36](https://github.com/pikachu364/S-MU2000-private-data/blob/main/R36_DATA/MIND55/MIND55.R36) — blob SHA `7f47e6d684f1a61445c2760c7565df0f1d8dc7aa`
- [rcm2smf/MIND55.mid](https://github.com/pikachu364/S-MU2000-private-data/blob/main/R36_DATA/MIND55/rcm2smf/MIND55.mid) — blob SHA `8f25723fb34166ada35508b00337025f0ff7b456`

Track 0の相対offset `0x140` のコメントイベントと続くcontinuationは、文字列 `VOICE RESEVE`（原ファイル上の綴り）を構成する。その直後、相対offset `0x168` から `0x1A4` に、次の16個のparameterイベントが連続する。

~~~text
DE 00 10 02
DE 00 11 03
DE 00 12 03
DE 00 13 06
DE 00 14 01
DE 00 15 00
DE 00 16 03
DE 00 17 02
DE 00 18 01
DE 00 19 01
DE 00 1A 00
DE 00 1B 00
DE 00 1C 00
DE 00 1D 00
DE 00 1E 02
DE 00 1F 00
~~~

先行イベントでdevice/model `10 42` とbase address `40 01` が設定されており、変換済みMIDIではaddress `40 01 10` から `40 01 1F` までの16個のGS SysEx parameter writeとして出力される。

対応する16値:
~~~text
02 03 03 06 01 00 03 02 01 01 00 00 00 00 02 00
~~~

これはbulk 16-byte writeではなく、16個の1-byte writeとして格納・出力される例。R36原本にあるparameter値とコメントの並びを直接確認できる。

### 57.4 BLUEOP88.R36：Track Exclusive内のbulk 16-byte write

対象:
- [BLUEOP88.R36](https://github.com/pikachu364/S-MU2000-private-data/blob/main/R36_DATA/BLUEOP88/BLUEOP88.R36) — blob SHA `1229a6966b306bd7ffd251abb572f19487695f5f`
- [rcm2smf/BLUEOP88.mid](https://github.com/pikachu364/S-MU2000-private-data/blob/main/R36_DATA/BLUEOP88/rcm2smf/BLUEOP88.mid) — blob SHA `da83ba83c56c7d08d6c64288b3799ae242d573c4`

Track 0の相対offset `0x7C` にTrack Exclusive event `98 00 00 00` があり、続くcontinuation dataから次のSysEx列を復元できる。

~~~text
41 10 42 12 40 01 10
03 00 02 00 00 00 00 00 07 00 04 00 01 02 00 06
16 F7
~~~

16-byte data:
~~~text
03 00 02 00 00 00 00 00 07 00 04 00 01 02 00 06
~~~

これもR36原本内に明示されたbulk Part Reserve形式のデータであり、変換済みMIDIだけから逆算したものではない。

### 57.5 RCP_DATAとG36_DATAの確認

- `BUTTFLY.RCP` 原本には `41 10 42 12 40 01 10` の並びが2箇所、`FC.RCP` 原本にも2箇所ある。RCP内にPart Reserve形式のSysEx dataが直接記録される例がある。
- `G36_DATA` の4つの原本 `.G36` と、確認した `rcm2smf` / `valleybell` MIDIには、GS Part Reserveの完全な `41 10 42 12 40 01 10` SysEx signatureは見つからなかった。
- R36のうち、RUSTY_GSとMIND55では `rcm2smf` MIDIにVoice Reserve相当のSysExがある一方、対応する `valleybell` MIDIでは同signatureが見つからなかった。BLUEOP88では両方の変換結果に同signatureがあるが、出力イベント数・内容の一対一対応までは未確認。

ユーザー指摘のとおり、`rcm2smf` 配下のMIDIは更新前の生成物として扱い、正解データの根拠にはしない。ただし上記3例は、元の `.R36` のUser Exclusive / Track Exclusive / parameter eventから値を直接確認できるため、変換済みMIDIとは独立に調査できる。

### 57.6 RAM dumpの評価

`ram-dumps` には `0x00000000-0x160000.txt`（約24 MB）と多数の範囲別dumpがある。確認した小範囲ファイル（例: `0x00041D00-0x200.txt`）はSH-4命令の逆アセンブル表記を含み、PC-98上のRecomposer用GSDファイルそのものとは確認できていない。

全RAM dumpからVoice Reserve値またはGSD buffer領域を網羅的に抽出したわけではない。現時点では、これらをGSDの実fixtureと断定しない。

### 57.7 Voice Reserveのoffset競合に対する証拠価値

**確認済み:**
- R36原本内に、16-byte Part Reserve dataのbulk形式（RUSTY_GS / BLUEOP88）と、16個の連続parameter write形式（MIND55）が存在する。
- RUSTY_GS / BLUEOP88の16-byte値は元R36の保存領域から直接読める。MIND55の16値も元R36のparameter event列から直接読める。
- RCP原本にも同addressのSysEx列が存在する。

**未解決:**
- これらはR36/RCP内に既に保存されたPart Reserve設定であり、ValleyBell方式またはJMPlayer方式でGSDから値を抽出した結果ではない。
- 同じ曲に対応する真正GSDがこのリポジトリ内で見つかっていないため、今回の値を使ってGSDの `+0x79` と `+0x00` のどちらが正しいかは判定できない。
- JMPlayerが参照したBAMBOO/3DAYS fixtureとの同一性も確認できない。

**次の有効な使い方:** これらのR36/RCPを、Part Reserveの16-byte値とSysEx checksumの既知サンプルとして保持する。GSDのoffset/order判定は、同じ曲の真正GSDが得られた時点で、R36/RCP内の既知値と比較する。異なる曲の値をGSDの正解として流用しない。

### 57.8 作業範囲

- 調査Markdownのみ更新。
- 製品ソース・テストコード変更なし。
- テスト実行なし。
- GSD offset競合の結論は変更せず、保留を維持。


## 58. R36サンプル対応GSDの所在とRecomposer 98 PART保存形式を追加調査（2026-12-17）

### 58.1 R36サンプルと同名のGSD/G36有無

`pikachu364/S-MU2000-private-data` のGit treeを、`main` と `analysis/recomposer95-disasm` の両branchでrecursive取得して確認した。

- どちらのbranchにも `.GSD` 拡張子のファイルは見つからなかった。
- `RUSTY_GS`、`MIND55`、`BLUEOP88` と同名のGSD/G36も見つからなかった。
- GitHub code searchでも上記3名称、`Voice Reserve`、`VOICE RESEVE`、`Part Reserve` に該当するファイル検索結果は得られなかった。ただし、code searchの未ヒットはリポジトリ内の全バイナリ内容に対する不存在証明ではない。

確認できたG36は以下のとおり。

| 場所 | ファイル |
|---|---|
| `G36_DATA` | `85SO018A/85SO018A.G36` |
| `G36_DATA` | `EVA3_22D/EVA3_22D.G36` |
| `G36_DATA` | `SAKURA/SAKURA.G36` |
| `G36_DATA` | `TAKARAJI/TAKARAJI.G36` |
| `レコンポーザ98 Ver.3.0` | `CM9708-1.G36` |
| `レコンポーザ98 Ver.3.0` | `CM9708-2.G36` |
| `レコンポーザ98 Ver.3.0` | `MY_FAVOR.G36` |
| `レコンポーザ98 Ver.3.0` | `NIGHT.G36` |

これらはR36サンプル3曲とbasenameが一致しない。曲内容・由来を照合していないため、別曲と断定するのではなく、現段階では対応関係未確認とする。

### 58.2 Recomposer 98のPART保存形式はRCP/R36/G36とは別系統

同branchの解析資料 `報告書/Yamaha_D1_D2_Recomposer98_V3/00_最初に読む.md` と `ログ/Yamaha_D1_D2_GS_SAVE_PART_5C31_writer接続確認_2026-12-12.md` を確認した。

解析資料が示す内容:

- GS版のSAVE(PART) entryは `5C31h`。writer候補 `20B4:4904h`（load-relative `25444h`）へ接続する。
- writerの通常書込み経路は、ASCII `R30PR` を含む8-byte headerとpayloadをDOS file writeする。
- SAVE(PART)のsuffix candidateは `.GRT`。LOAD(PART)は `.GRT` に加えて `.PRT` も検索する構造が解析されている。
- 解析資料自身が、通常のRCP/R36/G36 song containerとは異なるPART/PRT系file候補と評価している。
- payload schemaおよびpayload内の正確なbyte mappingは未確定。filename builderのruntime到達性などにも留保がある。

一方、今回recursive treeで `.GRT`、`.PRT`、`.R30PR`、`.GSD` のファイル名を検索したが、該当ファイルは見つからなかった。

したがって、Recomposer 98のPART保存形式は、Voice Reserveの保存先を探すうえで調査価値のある別候補だが、現時点で実payloadもVoice Reserve fieldも確認できていない。R30PRというmagicだけからGSDやVoice Reserveデータと同一視しない。

### 58.3 現時点の結論と次の調査

**確認済み**
- 今回確認した2 branchのtreeにはGSDファイルがない。
- R36の3サンプルと同名のGSD/G36は見つからない。
- Recomposer 98のPART保存経路にはR30PR headerとpayload writeがあり、suffix候補はGRT。これは通常のRCP/R36/G36とは別系統の保存形式候補である。
- PART payloadのschemaは解析資料上も未確定で、実ファイルも今回のtree内では確認できなかった。

**未解決**
- RUSTY_GS / MIND55 / BLUEOP88と同じ曲のGSD/G36、または同じ曲に対応するRecomposer PART保存ファイルの所在。
- R30PR payloadにPart Reserve/Voice Reserveの16値が含まれるか。
- 既知のR36 Part Reserve値とGSD offset候補を同一曲で照合できるか。

**次の優先調査**
1. 実際の `.GRT` / `.PRT` / R30PRファイルの所在を探す。入手できた場合はheaderとpayloadを分離し、既知の16-byte Part Reserve値との一致を調べる。
2. 8個のG36候補は、ヘッダー情報・曲名・track構成などを確認し、R36サンプルとの同一曲性を判断できる証拠がある場合だけ対応候補にする。
3. RAM dumpは、対象領域と保存形式の関係を特定してから検索する。無差別な文字列一致をVoice Reserveの証拠にしない。

GSDの `+0x79` とJMPlayerの `+0x00` の競合は引き続き保留する。製品コード・テストコードの変更およびテスト実行は行っていない。


## 59. MU2000 RAM dumpの由来とPART+ snapshotを区別して調査（2026-12-17）

### 59.1 RAM dump資料の対象範囲

ユーザー提供の `pikachu364/S-MU2000-private-data` にある `ram-dumps` を追加確認した。

参照:
- [ram-dumps README](https://github.com/pikachu364/S-MU2000-private-data/blob/data/split-rom-dump-0x4000/ram-dumps/README.md)
- [manifest.json](https://github.com/pikachu364/S-MU2000-private-data/blob/data/split-rom-dump-0x4000/ram-dumps/manifest.json)
- [script1.txt](https://github.com/pikachu364/S-MU2000-private-data/blob/data/split-rom-dump-0x4000/ram-dumps/script1.txt)
- [script2.txt](https://github.com/pikachu364/S-MU2000-private-data/blob/data/split-rom-dump-0x4000/ram-dumps/script2.txt)
- [00421590-0042158F.txt](https://github.com/pikachu364/S-MU2000-private-data/blob/data/split-rom-dump-0x4000/ram-dumps/00421590-0042158F.txt)

確認事項:

- READMEはこのディレクトリをMU2000調査用のRAM/ROM dump archiveと説明している。
- `script1.txt` は `tools/dump/sh2dis.py` に `R:\roms\mu2000_flash.bin` を入力し、複数のLOAD SITE周辺をSH-2逆アセンブルするPowerShell実行記録である。
- `script2.txt` もSH-2命令表記とMU2000メモリアドレスを含む逆アセンブル断片である。
- 従って、この資料群はMU2000側のfirmware/RAM調査資料であり、PC-98上のRecomposer 98実行ファイルやGSDファイルのRAM imageとは区別する。これらのSH-2 listingをGSDの構造証拠として扱わない。
- `00421590-0042158F.txt` の内容は190個のアドレス一覧で、Voice Reserve値やGSDデータ本体ではない。ファイル名の区間表記が何を意味するかは確認できていない。
- `ram-dumps/README.md` は小範囲extractの意味（code/table/data/mixed）や全dumpの完全なprovenanceが未確定と明記している。

### 59.2 PART+操作前後のRAM snapshot

READMEとmanifestに記載された6ファイルを取得し、base64内容をbinaryへ戻してbyte単位で比較した。各ファイルは262,144 bytes（0x40000 bytes）。

| 状態 | ファイル | README記載のfront-panel label | RAM address 0x0042158F |
|---|---|---|---:|
| baseline 00 | `baseline-before-part-00.bin` | A-port 01 part | `00` |
| PART+ 16 | `after-part-plus-16.bin` | B-port 01 part | `10` |
| PART+ 32 | `after-part-plus-32.bin` | C-port 01 part | `20` |
| PART+ 48 | `after-part-plus-48.bin` | D-port 01 part | `30` |
| PART+ 64 | `after-part-plus-64.bin` | A/D1 | `40` |
| PART+ 65 | `after-part-plus-65.bin` | A/D2 | `41` |

- README記載の `0x0042158F` の値列 `00, 10, 20, 30, 40, 41` は、6つの実snapshotを取得して照合した結果とも一致した。
- 6状態の全262,144-byte領域を走査し、この6値の列が完全一致するoffsetは `0x2158F` の1箇所だけだった。近傍byteはこの状態列では一定で、該当offsetの1 byteだけが上記の値へ変化する。
- baseline 00と各snapshotの差分byte数は、PART+16: 230、+32: 184、+48: 204、+64: 475、+65: 535。差分はこの1 byteだけではなく複数領域に散在する。capture timingや他の状態変化が分離されていないため、差分byteをすべてPART selector由来とはみなさない。
- READMEはfront-panel labelをuser-reported observationとし、RAM/ROMから独立decodeした結果ではないと留保している。また、正確なcapture timing等も未確認としている。
- `baseline-before-part-01.bin` もtree上に存在する（262,144 bytes、blob SHA `9b046050b38119252300756fe3abbd5de400861c`）が、READMEの6状態表とmanifestには載っていない。この追加baselineは `0x0042158F` が `00` であり、baseline 00と1,709 bytes異なる。文書化されたPART+系列に混ぜず、別captureとして扱う。

### 59.3 GSD / PART保存形式との関係

- `main`、`analysis/recomposer95-disasm`、`data/split-rom-dump-0x4000`、`docs/ram-dump-index` の4 branchのrecursive treeを確認したが、ファイル名拡張子 `.GSD`、`.GRT`、`.PRT`、`.R30PR` のファイルは見つからなかった。
- 今回確認したRAM snapshotはMU2000側のPART+操作に伴う状態変化を記録している。値 `0x0042158F` の意味はまだ確定しておらず、16-part Voice Reserve dataやRecomposer 98のGSD block offsetとの接続も確認できていない。
- したがって、このsnapshot結果はMU2000側のPART操作・selector状態を追う補助資料として保存する。ValleyBell方式 `+0x79` とJMPlayer方式 `+0x00` のどちらがGSDの正しいoffsetかを判定する証拠には使わない。

### 59.4 次の調査

1. MU2000側の調査を続ける場合は、SH-2 firmware内で `0x0042158F` を読み書きする参照元を追い、この1-byte値がどのstateを表すか確定する。現時点で確認したscript1/script2の抜粋には、当該アドレスそのものへの直接参照は見つかっていない（近傍の `0x004215E4`、`0x004215F6` 等の参照は存在する）。
2. GSD offset競合の解決には、引き続き同一曲の真正GSDとR36/RCP内の既知Part Reserve値、またはpayload schemaが判明したRecomposer PART保存ファイルが必要。
3. MU2000のRAM snapshot内で似た16-byte列を見つけても、address mapping、writer/read path、SysExとの対応が立証されるまではVoice Reserveと命名しない。

### 59.5 CI運用

- 調査記録などコード作成・修正を含まないコミットには、commit messageに `[skip ci]` を付ける。
- コードの新規作成・修正を含むコミットでは `[skip ci]` を付けず、CIを通常実行する。

GSDの `+0x79` とJMPlayerの `+0x00` の競合は引き続き保留する。今回も製品ソース・テストコードの変更およびテスト実行は行っていない。


## 60. PART+連動byteとSH-2側の近傍参照を照合（2026-12-17）

### 60.1 script2.txt内の直接参照検索

対象:
- `S-MU2000-private-data/ram-dumps/script2.txt`
- blob SHA: `1f937cf8e386fbfe561a69f88a528575ccdf3cee`

ファイル全体1149行を `004215[0-9A-F]{2}` で検索した結果、次のliteral address参照があった。

| SH-2 code address | literal RAM address | 命令の用途 |
|---|---|---|
| `0x10AC2E` | `0x004215E4` | R14にbase addressをロード |
| `0x1115DE` | `0x00421561` | R3にaddressをロードし、byte値を読む |
| `0x1122A0` | `0x004215E4` | R6にbase addressをロード |
| `0x112380` | `0x004215E4` | R4にbase addressをロード |
| `0x112B42` | `0x004215E4` | R13にbase addressをロード |
| `0x1132F0` | `0x0042155E` | R5にaddressをロードし、byte値を読む |
| `0x1132F4` | `0x0042155F` | R7にaddressをロードし、byte値を書き込む |
| `0x113318` | `0x0042155E` | R5にaddressをロードし、byte値を読む |
| `0x11331C` | `0x0042155F` | R7にaddressをロードし、byte値を書き込む |
| `0x113334` | `0x004215F0` | R2にaddressをロードし、byte値を書き込む |

**重要:** このlisting内に `0x0042158F` のliteral address参照は見つからなかった。これはscript2.txtに収録された1149行についての結果であり、MU2000 firmware全体に参照が存在しないことを意味しない。

### 60.2 0x00421561参照の意味とsnapshot値

SH-2 listingの `0x1115DE-0x1115E4` は、`0x00421561` のbyteを読み、値が `3` か比較する。

- listing上の処理: `MOV.B @R3,R0` → `EXTU.B R0,R0` → `CMP/EQ #3,R0`
- 6つのPART+ snapshotでは、`0x00421561` は全状態で `00`。
- したがって、今回のPART+系列で `0x00421561` が変化するselector byteであるという証拠はない。

### 60.3 0x004215E4をbaseにする別のデータ参照

`0x112380` の処理では、`0x004215E4` をbaseとしてbyte `[base+0x0E]` を読み、その値を13倍して `base+0x116` に加算する。listing上の算術から、helperへ渡すaddressは次の形になる。

`0x004215E4 + 0x0116 + 13 * *(uint8_t *)(0x004215E4 + 0x0E)`

`0x112B42` にも同じbase、stride 13、offset `0x116` を使う計算が見られる。これはbase付近にindex byteと13-byte strideのrecord arrayを持つデータ構造がある可能性を示す。ただし、helperの役割やrecordの意味はこのlisting断片だけでは確定しない。

- 6つのPART+ snapshotでは `0x004215E4` のbyte値は全て `04`。
- `0x0042158F` はこのbaseより `0x55` byte前に位置する（`0x004215E4 - 0x55 = 0x0042158F`）。
- したがって、現状では `0x0042158F` をこのbase-relative record arrayの一部とする根拠はない。

### 60.4 その他の近傍アドレスとのsnapshot比較

前回の6 snapshot（baseline 00、PART+16/32/48/64/65）からbyte値を再取得した。

| RAM address | baseline 00 | +16 | +32 | +48 | +64 | +65 | listingで確認した用途 |
|---|---:|---:|---:|---:|---:|---:|---|
| `0x0042155E` | `2C` | `40` | `3D` | `F8` | `EA` | `F0` | byte read |
| `0x0042155F` | `67` | `2C` | `B0` | `DE` | `57` | `99` | byte write |
| `0x00421561` | `00` | `00` | `00` | `00` | `00` | `00` | byte read、値3と比較 |
| `0x0042158F` | `00` | `10` | `20` | `30` | `40` | `41` | listing内の直接参照なし |
| `0x004215E4` | `04` | `04` | `04` | `04` | `04` | `04` | base address |
| `0x004215F0` | `00` | `00` | `00` | `00` | `00` | `00` | byte write |
| `0x004215F6` | `67` | `67` | `67` | `67` | `67` | `67` | script1で関数引数として渡される |
| `0x00421C54` | `00` | `00` | `00` | `00` | `00` | `00` | byte read（script2 0x1115E8以降） |

`0x0042155E/5F` はlisting上でread/writeされるが、snapshotでは値が大きく変化する。PART+操作だけに固有の変化か、capture間の別状態によるものかは未確定であり、PART selectorとは分類しない。

### 60.5 script1の0x004215F6参照

対象:
- `S-MU2000-private-data/ram-dumps/script1.txt`
- blob SHA: `d9cad5c76dcd71fdaceb187636e39eaab6c31955`

`0x0EDD82` で `0x004215F6` をR4へロードし、`0x000F28C6` を呼び出す際の引数として渡す。その直後の命令列には `R5=18`、続いて `R5=11` などが見えるが、呼び出し先関数の完全な引数規約・処理内容は未確認。

6 snapshotでは `0x004215F6` は全て `67` で、PART+操作系列では変化しない。従って `0x0042158F` と同じPART+ counterだとする根拠はない。

### 60.6 現時点の結論と次の調査

**確認済み**
- script2.txt内の1149行に `0x0042158F` のliteral address参照はない。
- `0x00421561` はSH-2コードから読み出され、値3と比較されるが、今回のsnapshotでは全て0。
- `0x004215E4` は別の処理でbase addressとして使われ、`base+0x116+13*n` 形式のrecord参照計算が見える。
- `0x0042155E/5F` はread/writeされるが、PART+系列の変化との因果は未確認。
- `0x004215F6` はscript1内で関数引数として渡されるが、snapshotでは一定値 `67`。

**未解決**
- `0x0042158F` を読み書きするfirmware側の実際の命令・関数。
- このbyteの意味がPART index、port selector、操作カウンター、または別のstateのどれか。
- そのstateとVoice Reserve/Part Reserveの16-byte dataとの関係。

**次の調査**
1. script1/script2の元となったfull disassemblyから、`0x0042158F` を直接参照するliteral pool、またはbase pointer + offsetによる間接参照を探す。
2. `0x004215E4` を使うhelper（`0x00145674`）と13-byte recordの用途を追い、`0x0042158F` との構造上の関係を確認する。
3. PART+操作前後のsnapshot差分は、capture timingと他の操作状態が統制されたデータが得られるまで相関として扱う。

今回もMU2000側のstate調査とGSD offset競合は分離する。ValleyBell `+0x79` とJMPlayer `+0x00` の競合は引き続き保留。製品ソース・テストコードの変更およびテスト実行は行っていない。


## 61. SH-2 helper 0x00145674の呼び出し規約と13-byte record参照を追加調査（2026-12-17）

### 61.1 調査対象と方法

対象:
- `S-MU2000-private-data/ram-dumps/script2.txt`
- blob SHA: `1f937cf8e386fbfe561a69f88a528575ccdf3cee`
- `S-MU2000-private-data/ram-dumps/script1.txt`
- blob SHA: `d9cad5c76dcd71fdaceb187636e39eaab6c31955`

前回のSection 60で確認した `0x00145674` 呼び出し箇所を再抽出し、call直前のR0/R1/R2等の設定、JSR delay slot、および呼び出し後の処理を比較した。またGitHub repository code searchで `145674`、`0042158F`、`mu2000_flash.bin`、`sh2dis.py` を検索したが、このrepository内の追加一致は得られなかった。

### 61.2 0x00145674の複数call site

script2には少なくとも次の呼び出しがある。

| call site | R2 | call直前/ delay slotで確認できる値 | 備考 |
|---|---|---|---|
| `0x10AC36-0x10AC3A` | `0x00145674` | R1=`0x004215E4+0x12`、delay slotでR0=`0x01074A00` | call後に別helper `0x001471A8` を呼ぶ |
| `0x111AA4-0x111AB0` | `0x00145674` | R14を基準にした処理。R0はPC-relative word `0x061D`をロード後、delay slotで `R0 += R14` | record/offset由来のaddress計算を含む |
| `0x112388-0x11239A` | `0x00145674` | R0=`0x004215E4+0x0116+13*n`、R1=`0x01074CB0` | nは `*(uint8_t *)(0x004215E4+0x0E)` |
| `0x112B44-0x112B4C` | `0x00145674` | R1=`0x004215E4+0x12`、delay slotでR0=R4 | 後続で別経路のhelper `0x0014716C` 等を呼ぶ |
| `0x112B64-0x112B68` | `0x00145674` | R1=`0x01074B79`、delay slotでR0=R4 | 直前の条件分岐により別のR1を選択 |

SH-2の `JSR @Rn` はdelay slot命令を実行するため、上表ではcall命令直後の命令も引数設定として扱った。

### 61.3 helperの役割について言えること

**確認済み**
- `0x00145674` は同じlisting内の複数箇所から呼ばれる共通helperである。
- call siteによってR0/R1の値は異なる。特に `0x112380` 系では、`0x004215E4` を起点とする13-byte stride record内の計算addressがR0に置かれ、R1には `0x01074CB0` が置かれる。
- 別のcall siteではR1に `0x004215E4+0x12` が置かれ、R0には `0x01074A00` またはR4由来の値が置かれる。
- したがって、このhelperは固定の単一address専用ではなく、複数のsource/destination候補またはcontextを引数で受け取る汎用処理である可能性がある。

**未確定**
- R0/R1のどちらがsource、destination、object、または別種のparameterなのか。
- helperがcopy、初期化、比較、登録、変換のどれを行うか。
- 13-byte recordの各fieldの意味。
- helper内部が `0x0042158F` を参照するかどうか。

call siteの引数配置だけからcopy関数などと断定することはできない。helper本体の命令列が必要である。

### 61.4 0x0042158Fとの関係

- 今回もscript2の範囲内に `0x0042158F` のliteral address参照は見つからなかった。
- helper `0x00145674` の引数に `0x004215E4` 由来のaddressが渡ることは確認できたが、`0x0042158F` はそのbaseより `0x55` byte前である。
- helperが `0x0042158F` を間接参照する証拠はない。現段階では両者を同じ構造体・stateとして扱わない。

### 61.5 調査上の制約と次の手順

- script1/script2はcall site周辺を選択して逆アセンブルした断片であり、`0x00145674` の関数本体を含まない。
- GitHub code searchでもhelper本体や元の `mu2000_flash.bin`、disassembler scriptの追加公開ファイルは見つからなかった。これはrepository内の検索結果であり、他branch・他repository・未indexファイルの不存在証明ではない。
- 次に必要なのは、元flash binaryまたは `0x00145674` を含む連続したSH-2 disassemblyである。入手できれば関数entryからreturnまでを解析し、R0/R1の役割、memory read/write範囲、13-byte recordとの関係を確定する。
- その後、`0x0042158F` が直接参照されるか、base-relative/indirect pointer経由で参照されるかを調べる。

今回もMU2000側PART+ state調査とGSDの `+0x79` / `+0x00` offset競合は分離する。GSD offset競合の結論は保留のまま。製品ソース・テストコードの変更およびテスト実行は行っていない。


## 62. rcm2smf upstream同期の実装反映と採否記録（2026-12-17）

### 62.1 比較基準
- upstream: [shingo45endo/rcm2smf](https://github.com/shingo45endo/rcm2smf) `master` HEAD `e7970973908ae2e49a64754a61fb1c395279f586`（2026-10-31）
- Glosa branch: `test/rcm2smf-upstream-d1-d2`
- 変更前Glosa HEAD: `9898522536cafe81d517e763aeb825a4b11946b1`
- 対象: `src/Glosa.Core/Rcp/RcpConverter.cs`、`tests/Glosa.Tests/RcpConverterTests.cs`

JavaScriptをそのまま移植せず、Glosaの既存Writerとevent modelに合わせて選択的に移植した。

### 62.2 取り込んだもの
| 項目 | 反映内容 | 根拠・留保 |
|---|---|---|
| Yamaha D1/D2 | D1=Yamaha Parameter、D2=Yamaha Device/Model | upstreamのEVENT_RCP定義とRecomposer 98内部handler解析が整合。全バージョンの外部RCP/G36仕様を実ファイルで独立証明したわけではない |
| Unknown event Step Time | 未知commandがF0未満ならST保持、F0以上ならST=0 | upstream `c845e963b0ceb17bb0cbce3c233bf787af2c6b9a` |
| Bank Select | E2はCC#0=vel/CC#32=0、E1はCC#0=0/CC#32=vel、その後Program Change | upstream `6c48eab5579fb3a88446714efb3c265f1e7e9cb5` |
| Poly Key Pressure | keyShift/PlayBiasを適用し、範囲外は12半音単位でfold | upstream `9b4dab39b7bd53e8b816f237c15fa98954076a8b`。foldingはupstreamコメント由来で独立実機確認なし |
| TrackEndなしの残存ノート | event列終端で残存gateを消化しNote Offを出し、EOT時刻を延長 | upstream `02bfe424c7de2c971d7c50f7fc2238c22ce970e5`。RCP2/G36 fixtureを追加 |

### 62.3 取り込まなかったもの
| 項目 | 今回の扱い | 理由 |
|---|---|---|
| [ch]置換と複数Port判定 | 見送り | Glosa既存テストは0～31の通し番号、upstreamはport内channel番号。MIDI_CH eventを含むspread判定も別仕様変更 |
| Channel OFF時のUser/Track Exclusive | 見送り | Glosa既存テストはchannel OFFでも[ch]を含まないUser Exclusiveを送る挙動を固定。SysEx互換性判断が必要 |
| Yamaha/Roland state・SysExのchannel OFF gating | 見送り | Glosaの既存SysEx方針と一貫した整理が必要なため、今回混ぜない |
| 7-bit範囲外値のmask | 見送り | upstreamのignoreOutOfRange相当設定がGlosaにない。現在のevent dropをmaskに変えると不正入力の扱いが変わる |
| Time Signature / MusicKey / ExternalCommand / KeyScan / UserPrg / MCP機能 | 見送り | Songモデル・SMF出力に関わる機能追加。別設計・テスト課題とする |
| GSD Voice Reserve offset | 保留 | ValleyBell +0x79とJMPlayer +0x00の競合は未解決。今回の同期根拠に流用しない |

### 62.4 追加・更新したテスト
- RCP2/G36双方でYamaha D1/D2のupstream側意味付けを検証。
- E2/E1双方でCC#0/CC#32のBank Select pairを検証。
- C4（F0未満）のST保持とF4（F0以上）のST不使用を分離。
- TrackEndなしのRCP2/G36 trackで残存Note Offを検証。
- 1イベントだけのTrackEndなしtrackも空track扱いで落とさないよう、track skip条件を修正してRCP2/G36双方で検証。
- RCP2/G36双方でKey PressureのkeyShift適用を検証。

### 62.5 未解決
- D1/D2はupstreamとRecomposer 98内部handler解析が一致するが、外部RCP/G36の全バージョンを実ファイルで独立確認する必要がある。
- Key Pressureの12半音foldingはupstream準拠の暫定移植。公式プレイヤーまたは既知ファイルで未検証。
- 実RCP/G36 corpusによるupstreamとのSMF byte-level比較は未実施。
- GSD offset競合、Recomposer 98 PART保存形式、MU2000 RAM dump解析は今回のコード変更対象外。

### 62.6 CI
製品コードとテストコードを変更するcommitのため、`[skip ci]` は付けずCIを通常実行する。調査記録のみのcommitとは区別する。


## 63. Windows実機テスト結果（ユーザー報告、2026-12-17）

### 63.1 ユーザー報告の結果

- Glosaは起動し、演奏できた。
- R36ファイルの自動機種判定は改善せず、MU2000として正しく判定されない問題が残った。
- ユーザーの確認では、画面上の対象機種表示はMU2000だが、出力側の設定／状態はGSになっている。そのため、送信されるSysExもGS向けになっているとの報告。
- テスト対象／環境としてユーザーから「S-MU2000」と報告された。具体的な接続構成やPort Map設定の詳細は未確認。

### 63.2 既知仕様との切り分け

Glosa READMEの説明では、プレイリストに表示される対象機種（target module）と、Port Map Settingsで指定する出力機種（output module）は別の概念である。出力機種は接続先MIDI機器のモデルを表し、曲の前に送るリセットメッセージも出力機種に基づく。

したがって、対象機種がMU2000と表示されていても、Port Map側の出力機種がGSならGS向けSysExが送られること自体は、現行設計上あり得る。これだけではSysEx変換の不具合とは断定できない。S-MU2000を実際の出力先として使うテストなら、該当Portの出力機種設定がMU2000になっているか確認が必要。

### 63.3 R36自動機種判定の扱い

今回取り込んだ変更は主にRCPイベントからSMFへの変換処理（RcpConverter）であり、ファイル名・タイトル・フォルダー・添付テキスト・MIDIデータ等を使う対象機種判定ロジックの修正ではない。よって、R36のMU2000誤判定が残ったことは今回の変換修正の失敗と直結させず、別課題として切り分ける。

次の調査では、誤判定したR36の実ファイル、検出に使われた情報、Preferencesの判定順序／TMIDI定義ファイル利用有無、Debug表示を確認し、判定ロジック側を追う。

### 63.4 現時点の判定

| 項目 | 実機結果 | 状態 |
|---|---|---|
| アプリ起動 | 起動できた | ユーザー報告で合格 |
| 演奏 | 演奏できた | ユーザー報告で合格。音色・音程・各種SysExの正確性までは未確認 |
| R36の自動機種判定 | MU2000誤判定が残る | 未解決。別課題として調査 |
| MU2000表示とGS出力の不一致 | 対象機種表示はMU2000、出力側はGSとの報告 | Port Mapの出力機種設定を確認するまで不具合とは断定しない |

今回はユーザー報告の記録のみ。製品コード・テストコードの変更およびテスト実行は行っていない。

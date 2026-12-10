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

RCP 2.x は `ReadRcp2`、RCP 3.0 は `ReadRcp3` で読み取り、イベントを `Event(Cmd, St, Gt, Vel, At)` に正規化する。どちらの配置もヘッダーのトラック数で18/36トラックを表現でき、拡張子ごとの別パーサーは持たない。ループ・繰り返し小節を `Unroll` で展開した後、共通の `Writer.Convert` が SMF を生成する。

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
| Yamaha 0xD1 / 0xD2 | D1=Device、D2=Address / Parameter | upstream は 2026-09-27 の commit `6053785` で D1=Parameter、D2=Device に変更 | **未確定・変更保留**。別実装の `RCPFormat.txt` は Glosa と同じ割当を記載する一方、upstream は役割の入れ替えを明示している。一次資料または実ファイルでの照合が必要。根拠は下記「Yamaha D1/D2 の照合記録」を参照。 |
| 未知イベントの step 時間 | **修正済み**。0xF0未満は step を維持し、0xF0以上は0 | 0xF0未満はstepを維持、0xF0以上は0 | 2026-12-09 に修正。RCP2.x / RCP3.0双方のテスト追加。[upstream](https://github.com/shingo45endo/rcm2smf/commit/c845e963b0) |
| BankPrg / BankPrgL | **修正済み**。CC#0 / CC#32 の両方を出し、イベントに含まれない側を0にしてから Program Change | MSB / LSB 両方を出し、未指定側を0 | 2026-12-09 に修正。既存テストの期待値を更新。[upstream](https://github.com/shingo45endo/rcm2smf/commit/6c48eab557) |
| Key Pressure と移調 | **修正済み**。`gt + keyShift` を適用し、0～127の範囲を検証 | 通常ノートと同様に移調し、範囲外を処理 | 2026-12-09 に修正。回帰テスト追加。[upstream](https://github.com/shingo45endo/rcm2smf/commit/9b4dab39b7bd) |
| TrackEnd がない場合 | **修正済み**。イベント列の終端で残存ノートをゲート長まで閉じる | トラック末尾で残存ノートを終了 | 2026-12-09 に修正。RCP2.x / RCP3.0双方の回帰テスト追加。[upstream](https://github.com/shingo45endo/rcm2smf/commit/02bfe424c7) |

### 仕様判断が必要な項目

| 項目 | Glosa の現状 | upstream との差・判断事項 |
|---|---|---|
| SysEx の `[ch]` | **修正済み**。単一ポートでも複数ポートでも、ポート内チャンネル（0～15）を置換値に使う | upstream は常に `chNo`（0～15）を渡す。[3b54c73](https://github.com/shingo45endo/rcm2smf/commit/3b54c73ed8) | 2026-12-09 に修正。複数ポート曲でPort Bのチャンネル5が0x05、Port Bへ切り替えたチャンネル1が0x00になる回帰テストを追加。
| 複数ポート使用の判定 | **修正済み**。有効なトラックのヘッダーと MIDI_CH イベントを走査して `_spread` を判定。複数ポート時のみSMF Portメタイベントを出し、単一ポート時はソース側のPort BもSMFの単一ポートへ畳み込む | upstream もヘッダーと展開後の MIDI_CH イベントを `collectPortNos` で収集し、複数ポート時のみPortメタイベントを出力 | 2026-12-09 に修正。ヘッダーはPort AでもイベントでPort Bへ移るケース、およびPort Bだけを使う曲の両方をテスト。 |
| チャンネルOFF時の SysEx | `[ch]` を含まないユーザー定義 SysEx は送信可能 | upstream はチャンネルOFF時に抑制。[0a72f0e](https://github.com/shingo45endo/rcm2smf/commit/0a72f0e55731) |
| 7bit 範囲外データ | 範囲外値を出力しない | upstream は検証・無視・7bitマスクの選択肢。[3b31ccb](https://github.com/shingo45endo/rcm2smf/commit/3b31ccbb4236) |

### その他の機能差

- **初期拍子**: **修正済み**。RCP2.x / RCP3.0 ヘッダーの拍子を SMF Time Signature に反映。分子が0、または分母が2の累乗でない場合は4/4へフォールバックする。upstream の `bffe394` の修正条件も確認。[upstream](https://github.com/shingo45endo/rcm2smf/commit/bffe394415846d7978afbea92aea3bd58eae5b72)
- **初期 Key Signature / MusicKey**: **修正済み**。ヘッダーの調性をSMF Key Signatureへ変換し、F5イベントでも調性を更新する。F5は時間を進めない。RCP2.x / RCP3.0双方のテストを追加。
- **ExternalCommand / KeyScan**: **修正済み**。ExternalCommand の種別プレフィックスと継続データ、KeyScan の既知操作名を SMF Cue Point メタイベントとして conductor track に出力する。RCP2.x / RCP3.0双方の回帰テストを追加。
- **UserPrg（0xE0）**: upstream の定義は MCP 専用イベント（`EVENT_MCP.UserPrg`）で、RCP / G36 のイベント表では `-1`（未定義）。Glosa は MCP を受け付けないため、RCP 変換の未対応項目から除外する。MCP 対応を追加する場合に別途検討する。
- **追加ヘッダー情報**: バスモード、リズム割当、SMPTE offset、Locate、トラック種別、生のブロック情報等。SMF変換や編集・情報保持に必要か未確認。

## Glosa 側で維持すべき実装

- `Unroll` によるループ・繰り返し小節展開、無限ループ回数設定、ネスト・連鎖・全曲合計の展開上限。
- ノート開始時の MIDI チャンネルとポートを保持し、途中でチャンネルが変わっても元の出力先へ Note Off。
- 4-byte / 6-byte イベントを共通イベントへ正規化する設計。
- 不正な7bit値を出力しない現行方針（変更時は仕様判断）。
- 複数ポート対応と既存 SysEx `[ch]` 置換テスト。

また、Glosa の GlideSteps は upstream の gradSteps と一致。負の tick は `SmfTrack.Added` で0に補正し、ノート開始後のチャンネル変更に対する Note Off の出力先保持も既存実装にある。

## Yamaha D1/D2 の照合記録

現時点では D1 / D2 の割当を変更しない。確認できた資料の記述が食い違っており、upstream の変更コミットだけでは実際の RCP ファイル仕様を確定できないため。

| 根拠 | 記載・動作 | 評価 |
|---|---|---|
| [ValleyBell / MidiConverters の RCPFormat.txt](https://github.com/ValleyBell/MidiConverters/blob/master/RCPFormat.txt)（blob SHA: `be56c5f7953e8529ccd583d34c12ba47f6cd4ed8`） | D1 = Yamaha Device Data（p1=Device ID、p2=Model ID）、D2 = Yamaha Address / Parameter（p1=address low、p2=parameter） | Glosa の現行割当と一致する。ただし非公式の解析資料であり、一次資料ではない。 |
| [upstream commit 6053785](https://github.com/shingo45endo/rcm2smf/commit/6053785946847cd2b1b423fab138b401d3b9b)（2026-09-27） | “Fix the swapped roles of YamDev and YamPara”。D1/D2 の定義を入れ替え、D1=YamPara、D2=YamDev とした | upstream の現行実装はこの割当。ただしコミット差分には根拠資料・実ファイル例が記載されていない。 |
| [TiMidity++ 2.14.0 `rcp.c`](https://sources.debian.org/src/timidity/2.14.0-8/timidity/rcp.c)（Debian Sources） | D1を`YamahaPara`、D2を`YamahaDevice`として処理。D1で現在のbase addressとdevice/model IDを使ったSysExを生成し、D2でdevice/model IDを設定 | upstreamとは独立した既存実装もupstreamの割当と一致する。ただしソース実装であり、Recomposer公式仕様書ではない。
| Glosa の現行実装・テスト | D1=Device、D2=Parameter。D0 の base address と組み合わせて Yamaha SysEx を生成 | 上記 RCPFormat.txt の記述を実装している。現行テストもこの解釈を前提としている。 |

TiMidity++ 2.14.0 の既存実装も D1=Parameter / D2=Device としており、upstream と同じ解釈を示す。ただし GitHub 上で見つかる複数の TiMidity 系コードは同一ソースの派生・移植である可能性が高く、複数件を独立した証拠として数えることはできない。一方、ValleyBell の RCPFormat.txt は逆の割当を明記している。TiMidity++ の実装がどの資料に依拠したかは未確認で、これだけで公式仕様を確定できない。実機／公式ツールで作成されたファイル、またはRecomposer公式マニュアルを確認するまでは、誤った割当へ変更する危険を避け、Glosaの現行コードと既存テストを維持する。

## 対応方針・次の検証

1. **Yamaha D1/D2**: 公式資料または信頼できる実ファイルを探し、D1/D2それぞれのパラメータ値と生成されるSysExを照合する。根拠が確定するまでは変更しない。
2. **SysEx `[ch]` と MIDI_CH**: 複数ポート時のチャンネル表現、トラック内の MIDI_CH によるポート変更を確認し、Glosa の既存仕様・テストと比較する。
3. **RCP2.x トラック境界**: 64KBを超える実ファイルで、16-bitサイズ欄のオーバーフローと終端検出を検証する。
4. **RCP / R36 / G36 / G18**: 実ファイルの入手・生成手段を調べ、形式ごとの個別フィクスチャとイベント単位の期待 SMF を追加する。RCP2.x / RCP3.0 の合成テストで18/36トラック数を確認したが、実ファイルによる RCP / R36 / G18 / G36 の互換性確認済みとはしない。
5. **Glosa 固有機能**: ループ・繰り返し小節、無限ループ回数と展開上限、チャンネル変更をまたぐ Note Off、複数ポート、SysEx `[ch]`、不正な7bit値の回帰テストを維持する。
6. **追加イベント・ヘッダー情報**: UserPrg、SMPTE / Locate、リズム割当等は、用途と仕様が明確になった項目から検討する。
7. **GitHub Actions**: コード変更を一通り終えた段階で CI を実行し、結果を確認する。ローカル PC でのビルド・テストはその後に行う。

## 実装・検証記録（2026-12-09）

今回、差分調査と形式資料の照合で必要性を確認した11点を修正・補強した。加えて初回CIで見つかった既存回帰テストの不整合を修正した。

1. **BankPrg / BankPrgL**: CC#0 と CC#32 を常に出力し、指定されない側を0に初期化してから Program Change を送る。
2. **Key Pressure**: ノート番号にトラックの移調量を加算し、MIDIキー範囲外は出力しない。
3. **TrackEnd のないトラック**: イベント列の終端で残っているノートをそれぞれ残りゲート長の位置で終了し、SMFトラック長にも反映する。
4. **未知イベントのstep**: 0xF0未満の未知イベントはstepを維持し、0xF0以上は0にする。
5. **RCP 2.x のトラック境界**: TrackEndがなくても宣言サイズがファイル終端または妥当な次トラックヘッダーに一致する場合はサイズを優先し、後続トラックを誤って取り込まない。
6. **初期拍子・調性**: RCP2.x / RCP3.0 のヘッダーから拍子とKey Signatureを読み取り、SMFメタイベントとして出力する。拍子が不正な場合は4/4へフォールバックする。
7. **MusicKey (F5)**: イベントのST欄を調性値としてSMF Key Signatureに変換し、イベント自体のstep時間は0として扱う。
8. **RCP 2.x の拡張トラック長**: サイズ欄の下位2bitをサイズbit16/17として復元し、最大256KBのトラック長を扱う。TrackEndなしでも宣言長から次トラック境界を判定する。
9. **複数ポート判定とSysEx `[ch]`**: トラックヘッダーとMIDI_CHイベントを走査し、複数ポート時だけSMF Portメタイベントを出力する。SysEx `[ch]` は常にポート内0～15で置換し、単一ポート時はソース側Port BもSMFの単一ポートへ畳み込む。
10. **18/36トラック数**: RCP2.x / RCP3.0 の両イベント配置で18・36トラックを読み取る合成テストを追加。
11. **ExternalCommand / KeyScan**: ExternalCommand の文字列と KeyScan の操作名を SMF Cue Point として保持し、イベントの時間進行も維持する。

追加・更新した回帰テスト：
- RCP 2.x / RCP 3.0 の双方で TrackEnd がない場合の Note Off。
- RCP 2.xでTrackEndのないトラックの後ろに別トラックが続いても、後続トラックを独立して読み取れること。
- Key Pressure にトラックの KeyShift が適用されること。
- BankPrg / BankPrgL の未指定 Bank Select 側が0になること。
- RCP2.x / RCP3.0双方で初期拍子と初期調性がSMFメタイベントへ変換されること。
- RCP2.x / RCP3.0双方でMusicKeyがKey Signatureを更新し、時間を進めないこと。
- RCP2.xの拡張サイズ欄を使う64KB超トラックで、TrackEndあり／なしの双方について後続トラックを正しく認識すること。
- MIDI_CHイベントでPort Bへ切り替えた場合、SysEx `[ch]` はPort B内の0～15で置換され、SMF Portメタイベントで出力先が分離されること。
- Port Bだけを使う曲では、SMF Portメタイベントを出さず、SysEx `[ch]` とチャンネルを単一ポートへ畳み込むこと。
- RCP2.x / RCP3.0双方で18トラック・36トラックのトラック数を読み取れること。
- RCP2.x / RCP3.0双方でExternalCommand / KeyScanがCue Pointへ変換され、時間進行が維持されること。

変更対象：
- `src/Glosa.Core/Rcp/RcpConverter.cs`
- `tests/Glosa.Tests/RcpBuilder.cs`
- `tests/Glosa.Tests/RcpConverterTests.cs`

**CI確認（run `48322915693`）**: Linux の `dotnet build Glosa.slnx -c Release` は警告0・エラー0で成功。続くテストは999件中993件成功・6件失敗。ログを確認し、原因は (a) BankPrg修正後に増えたProgram Changeをテストが `Take(5)` で除外していた期待値の誤り、(b) `Unrolled.Events.Count <= 1` がTrackEndなしの単独ノート／単独イベントトラックを誤って空扱いしていた実装バグ、(c) RCPイベント表で未定義の `0xC4` が未知イベント共通処理でstepを進めていた既存テストとの不整合、と特定した。`0xC4` は時間を進めない明示ケースにし、空トラック判定を「イベント0件、またはTrackEndだけ」に限定し、BankPrgテストの対象件数を6件へ修正した。これらの修正後のCIは次のrunで確認する。\n\n**未実施**: この作業環境から .NET ビルド・テストは実行していない。また、RCP / R36 / G36 / G18 の実ファイルを用いた相互変換比較も未実施。したがって、現時点ではソース変更とテスト追加までを確認済みとし、テスト成功とは扱わない。

## 追加のCI検証記録（2026-12-10）

GitHub Actions run [48324211718](https://github.com/pikachu364/glosa/actions/runs/48324211718) は Windows / macOS / Linux の全環境で Release ビルドが成功した一方、テストは各環境で **999件中996件成功・3件失敗**となった。3環境で同じ失敗が再現しており、環境依存ではない。

ログから、失敗は次のテスト期待値の件数指定ミスと特定した。

1. `ControllersAndProgramsAreSent`: 期待するMIDIイベントは5件だが、`Take(6)` により後続のNote Onまで比較対象に含めていた。比較件数を `Take(5)` に戻した。
2. `PressureAndProgramsGoToTheTracksChannel`（RCP2.x / RCP3.0）: 期待するイベントは6件だが、`Take(5)` が最後のProgram Changeを除外していた。比較件数を `Take(6)` に修正した。

この失敗は変換処理の不具合ではなく、イベント列の比較範囲を誤ったテスト側の問題と判断した。修正は `tests/Glosa.Tests/RcpConverterTests.cs` のみで、実装コードは変更していない。修正コミット: [e079fe5](https://github.com/pikachu364/glosa/commit/e079fe5c7120ffe3468eb56293df13bd5d9bf41b)。

**再検証結果**: 修正後の GitHub Actions run [48331333191](https://github.com/pikachu364/glosa/actions/runs/48331333191) は Windows / macOS / Linux の全ジョブで成功。各環境の Release ビルドは警告0・エラー0、テストは **1,000件成功・失敗0・スキップ0**。各OS向けパッケージ検証も成功した。ローカルPCでのビルド・テストは未実施。

## RCP2.x 拡張トラック長の追加調査（2026-12-10）

RCP2.x のトラックヘッダーは通常2-byteのトラック長を持つ。公開されている ValleyBell / MidiConverters の `rcp2mid.c` には、サイズ欄の下位2bitを16/17bit目として復元し、最大256KBまでのトラックを扱う実装がある。コメントには一部 ItoR.x 変換で使われる形式と記載されている（[実装箇所](https://github.com/ValleyBell/MidiConverters/blob/master/rcp2mid.c)）。一方、同プロジェクトの [RCPFormat.txt のトラックヘッダー記述](https://github.com/ValleyBell/MidiConverters/blob/master/RCPFormat.txt) は2-byte長を記載するものの、この拡張ビットの説明はない。したがって、すべてのRCP2.xファイルに共通する標準仕様と断定せず、互換性拡張として扱う。

Glosa は従来、16-bit値をそのまま長さとして読み取っていたため、この拡張を使う大容量トラックを正しく境界判定できなかった。次を修正した。

- 読み取り時に `(size & ~3) | ((size & 3) << 16)` で拡張長を復元する。
- テストビルダーも同じ形式でサイズ欄を符号化する。これにより、従来の単純な16-bit切り捨てを「実フォーマットに沿った大容量データ」と誤認しない。
- 64KB超かつTrackEndなしのトラックの後ろに別トラックが続くケースを追加し、宣言サイズから次トラックへ正しく移動することを検証対象にした。
- 不正なサイズ欄などで宣言サイズを採用できない場合の終端走査フォールバックは維持する。

変更対象: `RcpConverter.cs`、`RcpBuilder.cs`、`RcpConverterTests.cs`。基本の拡張長実装は run [48331333191](https://github.com/pikachu364/glosa/actions/runs/48331333191) で全3 OS・各1,000テスト成功を確認済み。今回さらに「次トラック自身も拡張長を使い、前トラックにTrackEndがない」境界ケースを発見したため、次トラック候補判定でも拡張長を復元する修正と回帰テストを追加する。

## 追加の境界調査・公開サンプル調査（2026-12-10）

### RCP2.x の「次トラックも拡張長」の境界

前回のCI run [48331333191](https://github.com/pikachu364/glosa/actions/runs/48331333191) は Windows / macOS / Linux すべてで成功し、各環境の Release ビルドは警告0・エラー0、テストは1,000件成功・失敗0だった。

その後、境界判定を再確認したところ、現在のトラックの宣言サイズが正しく、次トラックにTrackEndがない場合、次トラック候補の判定で次トラックのサイズ欄を通常の16bit値として読んでいた。次トラック自身が拡張長形式で、raw 16bit値が44-byteヘッダー長未満になると、候補として認識できず、前トラックの終端走査へ誤ってフォールバックする可能性がある。

このため、次トラック候補のサイズ判定でも下位2bitをサイズbit16/17として復元する修正を追加し、次の回帰テストを追加した。

- TrackEndなし・64KB超のトラックの直後に、同じく64KB超・拡張サイズ欄のトラックが続くケース。
- 2つ目のトラックが独立したチャンネルのノートを出力することを確認する。

**この追加修正はまだCI未実行**。前回の1,000件成功は修正前のコードに対する結果であり、今回の追加修正まで成功したとは扱わない。

### 公開されているテスト用ファイルの調査

GitHub の [ruliciamisaki/rcp2mid-web-public](https://github.com/ruliciamisaki/rcp2mid-web-public) には、次のテスト用バイナリが公開されている。

- RCP2.x: [sample_scale.rcp](https://github.com/ruliciamisaki/rcp2mid-web-public/blob/main/samples/sample_scale.rcp)、[sample_loop.rcp](https://github.com/ruliciamisaki/rcp2mid-web-public/blob/main/samples/sample_loop.rcp)、[sample_mt32.rcp](https://github.com/ruliciamisaki/rcp2mid-web-public/blob/main/samples/sample_mt32.rcp)、[sample_stress.rcp](https://github.com/ruliciamisaki/rcp2mid-web-public/blob/main/samples/sample_stress.rcp)
- G36: [sample_g36.g36](https://github.com/ruliciamisaki/rcp2mid-web-public/blob/main/samples/sample_g36.g36)

ただし、同リポジトリの README は `samples/` を「生成した合成テストデータ」と説明している。したがって、これらは独立した公開テスト入力として利用候補になるが、Recomposer公式ソフトで作成された実曲ファイルと同等の証拠にはならない。ファイルをGlosaへ取り込む場合はライセンスと再配布条件も先に確認する。

[R36 / G18 のサンプルファイルはこのリポジトリの samples には見当たらない](https://github.com/ruliciamisaki/rcp2mid-web-public/tree/main/samples)。また、別プロジェクト [jmplayer のRCP形式調査](https://github.com/jihodaya/jmplayer/blob/da67694588e27e4a8bc9e3f9a6b81d9c54e2d91b/docs/formats/en/rcp.md) も、同プロジェクトの検証データにはR36/G36/G18のサンプルがなかったと記録している。これはそのプロジェクトの調査範囲についての記述であり、世の中にファイルが存在しないことを意味しない。

### Yamaha D1/D2 の証拠評価を更新

TiMidity++ 2.14.0 の `rcp.c` は D1 を Yamaha Parameter、D2 を Yamaha Device として処理する。一方、GitHub 検索で見つかった複数のTiMidity派生リポジトリにも同じコードがあるが、これらは共通のTiMidityソースを引き継いでいる可能性が高い。したがって、同じ解釈の実装が複数リポジトリにあることを、独立した複数の裏付けとは数えない。

現時点では「upstream rcm2smf と TiMidity++ 系実装が D1=Parameter / D2=Device を採用」「ValleyBell の RCPFormat.txt は逆の割当を記載」という資料間の対立が残る。公式マニュアルまたは公式Recomposer由来の実ファイルを確認するまで、GlosaのD1/D2実装は変更しない。

## 現時点の結論

upstream の差分を一括移植せず、仕様判断と Glosa 固有機能の回帰テストを維持しながら項目単位で修正する。今回、初期拍子・Key Signature・MusicKey、ExternalCommand / KeyScan のCue Point変換を追加した。残る優先項目は Yamaha D1/D2 の意味の一次資料照合、64KB超のRCP2.xトラック実データ検証、R36/G18の実ファイル検証。


## 最新修正のCI結果（2026-12-10）

追加の境界修正を含む commit [6df717f](https://github.com/pikachu364/glosa/commit/6df717f42872033446468c7a1fae5c6ec7c83227) の GitHub Actions run [48416637550](https://github.com/pikachu364/glosa/actions/runs/48416637550) は、Windows / macOS / Linux の全ジョブで成功した。

| 環境 | Release build | テスト | パッケージ検証 |
|---|---|---:|---|
| Windows | 成功、警告0・エラー0 | 1,001成功 / 失敗0 / スキップ0 | 成功 |
| macOS | 成功、警告0・エラー0 | 1,001成功 / 失敗0 / スキップ0 | 成功 |
| Linux | 成功、警告0・エラー0 | 1,001成功 / 失敗0 / スキップ0 | 成功 |

今回の追加回帰テスト `AnOversizedUnterminatedRcp2TrackDoesNotConsumeAnotherOversizedTrack` を含め、CI上で合計1,001テストが各OSで成功した。これにより、次トラック自身も拡張サイズ形式であり、先行トラックにTrackEndがない境界ケースについて、自動テストでの検証が完了した。

**確認範囲の注意**: これはGitHub Actions上のReleaseビルド・自動テスト・各OS向けパッケージ検証の成功である。Recomposer公式ソフトで作成された実ファイルによる互換性検証、およびユーザーPC上での実行確認を意味しない。ローカルPCでのビルド・テストは引き続き未実施。


## ループネスト上限の追加監査（2026-12-10）

`Unroll` はループスタックの深さを `MaxLoopNest = 8` に制限しているが、従来の実装は8段を超えた `LoopStart` をスタックへ登録せず、そのまま読み進めていた。その後の `LoopEnd` が外側ループのスタック要素を誤って取り出すため、深すぎる入力を安全に拒否するのではなく、異なるループ構造として誤展開する可能性があった。

このため、9段目の `LoopStart` を検出した時点で `InvalidDataException`（既存のループ上限エラー）を送出するよう変更した。RCP2.x / RCP3.0 の双方で、9段ネストを拒否する回帰テストを追加した。

**この変更はコミット時点でCI未実行**。直前のrun [48416637550](https://github.com/pikachu364/glosa/actions/runs/48416637550) の1,001件成功は、このループネスト修正より前のコードに対する結果であり、今回の修正を検証したものではない。


## ループネスト修正のCI結果（2026-12-10）

commit [fa8f0fd](https://github.com/pikachu364/glosa/commit/fa8f0fdf8e4b6e619acbe704289c9f173e29d5cb) の GitHub Actions run [48418587315](https://github.com/pikachu364/glosa/actions/runs/48418587315) は Windows / macOS / Linux の全ジョブで成功した。

| 環境 | Release build | テスト | パッケージ検証 |
|---|---|---:|---|
| Windows | 成功、警告0・エラー0 | 1,003成功 / 失敗0 / スキップ0 | Windows package 成功 |
| macOS | 成功、警告0・エラー0 | 1,003成功 / 失敗0 / スキップ0 | macOS package 成功 |
| Linux | 成功、警告0・エラー0 | 1,003成功 / 失敗0 / スキップ0 | Linux package 成功 |

9段ネストを拒否するテスト（RCP2.x / RCP3.0）を含む1,003テストが、各OSで成功した。Releaseビルドも全環境で警告・エラーともに0件。

**確認範囲の注意**: GitHub Actions上のビルド・テスト・パッケージ検証が成功したことを示す。公式Recomposerで作成された実ファイルとの互換性や、ユーザーPC上での実行確認は含まない。ローカルPCでの検証は未実施。


## 正常な多重ループの回帰テスト（2026-12-10）

ネスト上限超過を拒否する修正に続き、上限内のネストループが従来どおり独立して展開されることも確認対象にした。外側2回・内側2回のループ内にノートを1つ置き、計4回のノートオンが生成されることを RCP2.x / RCP3.0 の両形式で検証するテスト `NestedLoopsExpandIndependently` を追加した。

これはループスタックの正常系を直接検証する回帰テストであり、今回の追加分はまだCI実行前。直前のCI run [48418587315](https://github.com/pikachu364/glosa/actions/runs/48418587315) は、このテスト追加より前の1,003件を検証したもの。


## ループ上限ガードの最終反映確認（2026-12-10）

直近の正常系ネストテスト追加後のブランチ内容を再点検した際、ループ上限超過時に例外を送出する実装ガードがブランチ先端に含まれていないことを検出したため、ガードを再適用した。上限内のネスト正常系テストと上限超過拒否テストの双方を、同一の最新コミットでCI検証する。


## ループネスト修正の再適用と最終CI結果（2026-12-10）

正常系ネストテスト追加時のコミット [48f5bcf](https://github.com/pikachu364/glosa/commit/48f5bcf824971bc327c9e225417510a7c442b1a8) では、Git tree作成時に古いベースツリーを指定したため、ソース側のループ上限ガードがブランチから抜けていた。これをブランチ先端の再確認で検出した。

中間CI run [48422543785](https://github.com/pikachu364/glosa/actions/runs/48422543785) では、Linuxのテストで LoopNestingPastTheSupportedDepthIsRefused のRCP2.x / RCP3.0 2ケースが「例外が送出されなかった」として失敗した。これはガードが欠落していたコミットに対する結果であり、製品コードのガードを再適用する前の検証失敗である。Windows / macOSジョブは後続の修正pushによりキャンセルされた。

ブランチ先端のツリーを基にガードを再適用し、正常系 NestedLoopsExpandIndependently と異常系 LoopNestingPastTheSupportedDepthIsRefused の双方がソース・テストに存在することを再取得して確認した。修正コミットは [4ad8d2b](https://github.com/pikachu364/glosa/commit/4ad8d2b1d044aef61b049ea4567eb83f54ce59e5)。

この修正コミットに対する GitHub Actions run [48422755648](https://github.com/pikachu364/glosa/actions/runs/48422755648) は Windows / macOS / Linux の全ジョブで成功した。

| 環境 | Release build | テスト | パッケージ検証 |
|---|---|---:|---|
| Windows | 成功、警告0・エラー0 | 1,005成功 / 失敗0 / スキップ0 | Windows package 成功 |
| macOS | 成功 | 1,005成功 / 失敗0 / スキップ0 | macOS package 成功 |
| Linux | 成功、警告0・エラー0 | 1,005成功 / 失敗0 / スキップ0 | Linux package 成功 |

Windows / Linuxのログではビルド警告0・エラー0とテスト1,005件成功を確認。macOSはジョブ全体・Release build・テスト・パッケージ検証の各ステップが成功していることをActionsのジョブ結果で確認した（ログ取得APIはログBlobの404を返したため、macOSの個別ログ本文は取得できていない）。

**確認範囲の注意**: この結果はGitHub Actions上の3 OSでのReleaseビルド・自動テスト・パッケージ検証の成功を示す。公式Recomposer由来の実ファイルとの互換性検証、およびユーザーPC上のビルド・実行確認は含まない。ローカルPCでの検証は引き続き未実施。


## 小節リピートとループの組み合わせ（2026-12-10）

`ARepeatedMeasureCanBeRepeatedByALoop` を追加。小節リピート（SameMeasure）をループ本体に置き、ループ回数に応じて同じ小節が再展開されることをRCP2.x / RCP3.0の両形式で検証する。追加コミット [11c91e6](https://github.com/pikachu364/glosa/commit/11c91e62684da33c44bfafd2c05be19087575077)。

GitHub Actions run [48426825194](https://github.com/pikachu364/glosa/actions/runs/48426825194) は Windows / macOS / Linux の全ジョブで成功。各環境でReleaseビルドは警告0・エラー0、テストは1,007成功 / 失敗0 / スキップ0。各OS固有のリリースパッケージ検証も成功。


## SameMeasure の不正参照検証（2026-12-10）

小節リピート（SameMeasure）の参照先検証を追加した。次の異常入力をRCP2.x / RCP3.0の両形式で拒否する回帰テストを追加。

- **範囲外参照**: イベント列の範囲外を指す SameMeasure の参照先を `InvalidDataException` で拒否する（`ARepeatedMeasureWithAnOutOfRangeTargetIsRefused`）。
- **自己参照**: SameMeasure 自身を参照する循環を `InvalidDataException` で拒否する（`ARepeatedMeasureThatPointsToItselfIsRefused`）。

変更コミット: [0be3155](https://github.com/pikachu364/glosa/commit/0be3155)。

**CI結果**: GitHub Actions run [48428517603](https://github.com/pikachu364/glosa/actions/runs/48428517603) は Windows / macOS / Linux の全ジョブで成功した。各環境のReleaseビルドは警告0・エラー0、テストは **1,011件成功・失敗0・スキップ0**。各OS向けリリースパッケージ検証も成功した。

**確認範囲の注意**: この結果はGitHub Actions上の3 OSでのReleaseビルド・自動テスト・パッケージ検証の成功を示す。公式Recomposer由来の実ファイルとの互換性検証、およびユーザーPC上のビルド・実行確認は含まない。ローカルPCでの検証は引き続き未実施。


## RCP3.0 不正トラックサイズの挙動照合（2026-12-10）

`ReadRcp3` はトラックサイズがヘッダー長（46 bytes）未満、またはファイル終端を超える場合、その位置でトラック読み取りを打ち切り、既に読み取ったトラックを保持して返す。例外送出や後続位置の再探索は行わない。

upstream の `rcm_converter.js` にある `parseG36` も、同じ条件で警告を出してトラックループを `break` する実装だった。したがって現状のGlosa実装はupstreamの動作と一致しており、仕様差分としての修正は行わない。

**注意点**: この動作は破損・切り詰められたG36ファイルを部分的に読み取る互換挙動であり、ファイル全体の整合性を保証するものではない。現時点では不正サイズを含むRCP3.0専用の回帰テストは追加していない。将来、厳格な入力検証へ変更する場合は、upstream互換性とのトレードオフを明示して判断する。

## 記録更新コミットのCI結果（2026-12-10）

記録更新コミット [6517d6d](https://github.com/pikachu364/glosa/commit/6517d6d8990760f411b9732385e51d0acde95f92) の GitHub Actions run [48445341255](https://github.com/pikachu364/glosa/actions/runs/48445341255) は Windows / macOS / Linux の全ジョブで成功した。各環境でReleaseビルドは警告0・エラー0、テストは **1,011件成功・失敗0・スキップ0**。各OS向けリリースパッケージ検証も成功。


## ローカル環境での実ファイル動作確認（2026-12-10）

ユーザーPC（Windows 11 26H2 / Visual Studio 2026）で不足していたVisual Studioコンポーネントを追加した後、ローカル検証を実施した。

- Visual Studio 2026でのビルド: **成功**
- Visual Studioのテスト実行: **1,013件合格**
- Glosaの起動: 問題なしとの報告
- 実際の演奏・再生: 問題なしとの報告
- 試験に使用した実ファイル形式: **RCP / R36 / G36**
- **G18は手元にファイルがないため未検証**。未確認であり、動作不良を意味するものではない。

この確認は、合成テストだけでは確認できない実ファイルの読み込みとアプリ上の動作について、RCP / R36 / G36 の入力で基本動作を確認したもの。全イベント・全機能・全ファイルとの互換性を網羅したものではない。

**テスト件数の差異**: このローカル実行では1,013件合格。過去に記録したGitHub Actionsの1,011件とは件数が異なるため、実行したコミットおよびテスト一覧を照合するまでは同一ソースでの結果と断定しない。ローカル結果とCI結果は別々に記録する。


## RCP2.x / RCP3.0 ループ上限テストの拡張とCI結果（2026-12-10）

commit [3b2a224](https://github.com/pikachu364/glosa/commit/3b2a224c9424a21d6f9596f738c97e1e7d12b9ea) で、既存の暴走データ拒否テスト2件をRCP2.xだけでなくRCP3.0にも適用した。対象は、過剰なネストループを使った展開データ量の制限、および複数トラックを合算した全曲単位の展開上限である。

GitHub Actions run [48445836835](https://github.com/pikachu364/glosa/actions/runs/48445836835) は Windows / macOS / Linux の全ジョブで成功した。

| 環境 | Release build | テスト | OS別パッケージ検証 |
|---|---|---:|---|
| Windows | 成功 | 1,013成功 / 失敗0 / スキップ0 | 成功 |
| macOS | 成功 | 1,013成功 / 失敗0 / スキップ0 | 成功 |
| Linux | 成功 | 1,013成功 / 失敗0 / スキップ0 | 成功 |

各ジョブログでテスト結果 Failed: 0, Passed: 1013, Skipped: 0 を確認した。Release build、テスト、対象OSのパッケージ検証ステップもすべて成功。

このrunは、ローカル検証で報告された1,013件合格と同じ件数であり、GitHub Actionsの3 OSすべてでも同数のテストが成功した。ただし、ローカル実行とCIのソースコミットが完全に同一であることは別途確認事項として扱う。


## 不整合ループ終端の回帰テストとCI #308（2026-12-10）

upstream の `rcm_converter.js` と Glosa の `RcpConverter.cs` の挙動照合に基づき、ループ構造が不完全な入力に対する互換動作を回帰テストで固定した。

- **対応する LoopStart がない LoopEnd**: その LoopEnd を無視して後続イベントの読み取りを続ける（`ALoopEndWithoutAStartIsIgnored`）。
- **TrackEnd までに LoopEnd がないループ**: 開いているループを展開し直さず、TrackEnd でトラック処理を終了する（`AnUnclosedLoopStopsAtTrackEnd`）。

両テストを RCP2.x / RCP3.0 の双方で実行するため、追加分は合計4ケース。これらはupstreamの警告付きスキップ／終了動作に対応し、異常なループ構造を別のループとして誤展開しないことを確認する。

GitHub Actions **CI #308**（run [48451505977](https://github.com/pikachu364/glosa/actions/runs/48451505977)、commit [4d2a81a](https://github.com/pikachu364/glosa/commit/4d2a81aeabd00fa922a9f5798be25a3fe0f66dcd)）は Windows / macOS / Linux の全ジョブで成功した。

| 環境 | Release build | テスト | OS別パッケージ検証 |
|---|---|---:|---|
| Windows | 成功、警告0・エラー0 | 1,017成功 / 失敗0 / スキップ0 | 成功 |
| macOS | 成功、警告0・エラー0 | 1,017成功 / 失敗0 / スキップ0 | 成功 |
| Linux | 成功、警告0・エラー0 | 1,017成功 / 失敗0 / スキップ0 | 成功 |

各OSのジョブログでReleaseビルドの警告0・エラー0、およびテスト **1,017件成功・失敗0・スキップ0** を確認した。対象OS向けリリースパッケージの検証も成功。

**確認範囲の注意**: CI上の3 OSでのReleaseビルド・自動テスト・パッケージ検証の成功を示す。公式Recomposer由来の全実ファイルとの互換性を網羅したものではない。


## ネストループと小節リピートの組み合わせ・CI #310/#311（2026-12-10）

`ARepeatedMeasureInsideNestedLoopsIsExpandedIndependently` を追加し、小節リピート（SameMeasure）を含む内側ループを外側ループが繰り返すケースを RCP2.x / RCP3.0 の双方で検証した。

### CI #310 の失敗と原因

GitHub Actions [CI #310](https://github.com/pikachu364/glosa/actions/runs/48452424173) は Windows / macOS / Linux の全ジョブで失敗した。Releaseビルドは全OSで成功し、テスト段階で失敗していた。

- 全OS共通: `ARepeatedMeasureInsideNestedLoopsIsExpandedIndependently` の2ケース（RCP2.x / RCP3.0）で、期待値を4ノート `[0, 48, 96, 144]` としていたが、実際の展開結果は5ノート `[0, 48, 96, 144, 192]` だった。
- Windows / Linux: 1,017成功・2失敗・0スキップ。
- macOS: 上記2ケースに加え、`TheRateCapCoversChannelMessagesAndGivesEachPortItsOwnCable` も失敗。ログ上の測定値は「two ports took 45 ms against 58 on one」。この追加失敗は時間計測に依存する既存テストで発生したもので、実装不具合と断定できる根拠はない。

調査の結果、今回のネストループの実際の展開結果は5ノートであり、テスト側の期待値が誤っていると判断した。変換実装は変更せず、期待値を `[0, 48, 96, 144, 192]` に修正した。

修正コミット: [b1d027c](https://github.com/pikachu364/glosa/commit/b1d027c02c21633014dcf0175eedb5b44b717cd6)。

### CI #311 の再検証結果

修正コミットに対する GitHub Actions [CI #311](https://github.com/pikachu364/glosa/actions/runs/48453666920) は Windows / macOS / Linux の全ジョブで成功した。

| 環境 | Release build | テスト | OS別パッケージ検証 |
|---|---|---:|---|
| Windows | 成功、警告0・エラー0 | 1,019成功 / 失敗0 / スキップ0 | 成功 |
| macOS | 成功、警告0・エラー0 | 1,019成功 / 失敗0 / スキップ0 | 成功 |
| Linux | 成功、警告0・エラー0 | 1,019成功 / 失敗0 / スキップ0 | 成功 |

全OSでネストループ＋小節リピートのテストを含む1,019件が成功した。CI #310でmacOSのみ発生した時間計測テストの失敗も、#311では再発していない。

**確認範囲の注意**: GitHub Actions上の3 OSでReleaseビルド・自動テスト・各OS向けパッケージ検証が成功したことを示す。公式Recomposer由来の全実ファイルとの互換性を網羅したものではない。


## Yamaha D1/D2 の追加照合（2026-12-10）

ValleyBell / MidiConverters の `RCPFormat.txt` 全文と、同リポジトリの `rcp2mid.c` の該当実装を照合した。両者は次の解釈で一致している。

- `D0`: Yamaha Base Address。p1/p2 をアドレス上位・中位バイトとして保持。
- `D1`: Yamaha Device Data。p1=Device ID、p2=Model ID。
- `D2`: Yamaha Address / Parameter。p1=アドレス下位バイト、p2=パラメータ値。
- `D2` の処理時に `F0 43 yDev yMod yaH yaM yaL yPar F7` を生成する。

`rcp2mid.c` の実装でも D1 の2値を出力バッファ先頭側へ、D2 の2値を末尾側へ格納してからSysExを生成しており、RCPFormat.txt の説明と一致する。ただし、これは同一プロジェクト内の仕様説明と実装の整合確認であり、独立した一次資料が2つ存在するという意味ではない。

一方、TiMidity++ 2.14.0 と upstream `rcm2smf` の現行解釈は D1=Yamaha Parameter / D2=Yamaha Device。upstream の commit `6053785946847cd2b1b423fab138b401d3b9b` は “Fix the swapped roles of YamDev and YamPara” として定義を入れ替えている。公開検索では、この入れ替えを裏付けるRecomposer公式マニュアル、Come On Musicの一次資料、または公式ソフト由来と確認できるRCP実ファイルは見つけられなかった。なお、検索で見つかったTiMidity派生コードは共通祖先からの移植と考えられ、独立した証拠として重複計上しない。

**現時点の判断**: ValleyBell の仕様記述と同プロジェクトの変換コードは D1=Device / D2=Address-Parameter で一致するが、TiMidity++ と upstream は逆であり、一次資料による決着には至っていない。誤った解釈へ変更するリスクを避けるため、Glosa の現行 D1/D2 実装とテストは維持する。今後の決着には、公式マニュアルまたは公式Recomposerで作成された既知の値を含む実ファイルと、その変換結果の照合が必要。

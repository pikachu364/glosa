# tone-browser 取り込みデータの調査

- Glosa 側: `src/Glosa.Core/Emulation/SoundCanvasTones.txt`
- upstream: [shingo45endo/tone-browser](https://github.com/shingo45endo/tone-browser)
- Glosa のデータが参照する upstream コミット: `f424a483b3eb6cb746087a6e575cc75b57d2c6b3`
- 比較した upstream HEAD: `164fa0c15bbc2f6e04c88e2a881bcb4987dfeafc`（2026-10-04）
- 関連する全体監査: [THIRD_PARTY_AUDIT.md](../../THIRD_PARTY_AUDIT.md)

## 比較対象

Glosa の `SoundCanvasTones.txt` に含まれるモデルに対応する JSON のうち、次のモデルを比較した。

- SC-33
- SC-55mkII
- SC-88
- SC-88Pro
- SC-8850

Glosa が利用する音色・ドラムマップに関係する `toneMaps` と `drumMaps` は、比較した対象モデルで差分がなかった。

## 調査結果

SC-33 と SC-55mkII の JSON ファイル自体には変更があったが、確認した変更はマップ以外のデータであり、Glosa が生成済みテーブルとして取り込んでいる音色・ドラムマップには影響しない。SC-88、SC-88Pro、SC-8850 についても、今回比較したマップに差分は確認されなかった。

upstream には Glosa が現在使用していない新しいモデルデータも追加されているが、現行 `SoundCanvasTones.txt` の生成対象ではない。

**判断:** 今回確認した upstream の差分を理由とする `SoundCanvasTones.txt` の再生成は不要。参照コミットのコメントを最新確認値に更新することは可能だが、実データの変更は必要と確認されていない。

## 調査範囲の制約

比較範囲は Glosa が使用するモデルの音色・ドラムマップ。tone-browser 全モデルの全フィールドや、将来追加されるモデルまで網羅した監査ではない。新しいモデルを Glosa で利用する場合や、既存モデルの toneMaps / drumMaps に upstream 差分が生じた場合は再比較する。

## 参照

- [tone-browser の比較](https://github.com/shingo45endo/tone-browser/compare/f424a483b3eb6cb746087a6e575cc75b57d2c6b3...164fa0c15bbc2f6e04c88e2a881bcb4987dfeafc)
- [Glosa の SoundCanvasTones.txt](https://github.com/pikachu364/glosa/blob/chore/update-third-party-notices/src/Glosa.Core/Emulation/SoundCanvasTones.txt)

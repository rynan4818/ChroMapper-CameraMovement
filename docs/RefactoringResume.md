# CameraMovement リファクタリング再開メモ

更新: 2026-09-27。B00～B20を完了し、実機指摘への追加対応B21-1でブックマーク操作パネルを復元しました。**B21-1修正版についてユーザーから「問題有りません」と確認済みです。B09-4からやり直さないでください。**

## 2026-10-04のUI追加変更

ユーザー承認により可変長コマンド一覧、Ease、Del&Paste、More Settings下段の配置を追加変更した。その後の実機指摘と追加指示を受け、全体幅を750×55へ戻し、現在ブックマーク表示を448へ拡大、Moveを下段右端へ移動、stopを幅64の一覧の先頭・初期選択へ統合した。選択文字の内側余白も修正し、誤操作防止の追加指示に従い＋を一覧の左側へ配置済み。さらに承認済みの追加修正として、Check／Changeで開くプレビューのコマンド入力欄へ初回だけフォーカスと全選択を適用した。設定画面がブックマークパネルの後ろに隠れる実機指摘にも承認後に対応し、設定画面を表示時に前面へ移し、ブックマークのEase終了時には元の表示順へ戻すよう修正済み。配布指示によりAssemblyVersion／AssemblyFileVersionを1.14.1.5へ更新し、現在の修正を日本語箇条書きのコミットにまとめる。最新のDLL・配布ZIPと検証記録は `artifacts/release-1.14.1.5-20261004/`。[今回の結果](BookmarkUiUpdate-20261004.md)を先に参照すること。1.14.1.5のDLL配置・自動検証まで完了、修正版の実機確認待ち。下記の「問題有りません」は2026-09-27時点の履歴であり、今回の修正の実機確認を意味しない。

## 最初に確認するもの

- 対象: `D:/PROGRAM/C#/ScriptMapper/ChroMapper-CameraMovement`
- ブランチ: `refactor/cameramovement-incremental`
- 現在地は `git status --short` と `git log -5 --oneline` で確認。B21-1がブックマーク操作パネル復元の区切り。未コミット作業を捨てるreset/checkoutは行わない。
- [最終確認と残件](RefactoringReview.md)、[開発案内](DevelopmentGuide.md)、[検証手順](../tests/README.md)、[計画](RefactoringPlan.md)、[実施記録](RefactoringProgress.md)、[全ファイル一覧](RefactoringCoverage.csv)が一次資料。
- ブロックごとの結果は `docs/refactoring/`、詳細ログは `artifacts/refactoring/`。結果記録は履歴で、過去の「未修正」を現在の状態と取り違えない。

## 継続する承認・制約

- 承認済み範囲は、小ブロックごとの修正 → 関連検査 → 差分レビュー → 日本語箇条書きのローカルコミット。既に承認された通常コミットは繰り返し確認しない。
- **サブエージェント禁止**。DLL配置は2026-09-27のユーザー指示で許可済み。ChroMapperを自動起動・終了・操作しない。
- push/merge/reset/公開、実ChroMapper起動・再起動・操作は行っていない。実機確認はユーザー担当。
- 他repo/Core/ホストソースは変更しない。UIは簡単な英語、hover最小限。検査成功を実機確認と同一視しない。
- 新たな機能や承認済み計画を越える仕様変更は、ユーザーの規則に従い設計を提示してOK後に着手。

## 完了した範囲

B00～B08は中断前、B09-4～B20は今回の再開で実施。カメラ、Spline、モデル、Recorder、イベント、Window/OSC、package、scene/UIの所有・取消・終了、両ビルドと配布物を整理した。

B19の本体入力lease残留、modeのshutdown再有効化、遅延model/Recorder結果、資源残留、旧手動生成、未読込Spring Bone等は、それぞれ再現/検証して独立コミット済み。B20で旧csprojの言語指定を揃え、`build-package.ps1 -NoDeploy`、共通配布文書、結合DLL検査と再実行スクリプトを追加した。

最終自動検査はB20-3:
Command 31,398 / Bookmark 73 / Input 777 / ScriptMapperInputs 127 / Runtime 134。
追加21系統すべて成功、結合DLL 19項目・全1,040型ロード成功。
本体UI・モデル描画・URP・他プラグイン・実モニター/OSC機器・HTTP等は未確認。

## B21-1の追加対応

- ブックマーク操作パネルはキーバインド機能追加前の76cb7b3の750×55・キー一覧なしを基準とする。e82b6d0/B00の拡大済みUIへ戻さない。
- キー割当とBefore/After機能は維持。27箇所の寸法・配置・文字設定が旧版と一致し、他UIソースの変更なし。
- 関連検査: Command 31,399 / Input 777 / Bookmark 73 / UI lifetime 10 / PackageNative 19（1,040型）。両Releaseと関連buildは警告・エラー0。詳細は[検証結果](refactoring/B21-1-Result.json)。
- B21-1修正版（7fcbf6f）は2026-09-27に配置済み。ユーザーから「問題有りません」と報告され、この修正の実機確認は完了。配置DLLのSHA256は再照合済み。他領域の実機項目まで一括確認済みとは扱わない。

## 次の進め方

1. ユーザーの実機結果が届いたら、再現条件・ログ・対象commitと照合する。
2. 問題があれば責務1つに絞り、再現 → 修正 → 関連検査 → ローカルコミットの順で進める。
3. 確認用DLLの更新は承認済み。ChroMapperの停止を確認し、既存DLLをPlugins外へバックアップして、検証済みpackageと配置先のSHA256を照合する。アプリを自動終了・起動しない。
4. 必要な実機結果が揃った時点で計画全体の完了判定を更新する。現状の完了表現は「実装・自動検証完了、実機確認待ち」。

継続依頼の例:
「RefactoringResume.mdとRefactoringReview.mdを読み、今回の実機確認結果に対応してください。引き続きサブエージェントは禁止し、修正ごとに検証・コミットしてください。確認用DLLはChroMapperの停止確認後に配置してください。実機操作は私が行います。」

## 環境と保全

- MSBuild: `C:/Program Files/Microsoft Visual Studio/18/Community/MSBuild/Current/Bin/MSBuild.exe`
- dotnet: 10.0.401
- 検証Unity: `C:/Program Files/Unity/Hub/Editor/2021.3.45f2/Editor/Unity.exe`
- 隔離project: `C:/Users/Ryuichi/.codex/visualizations/2026/09/23/01a0ce09-66e7-7303-83ad-7c2d5a324228/UnityInputValidation`
- host: `C:/TOOL/ChroMapper/ChroMapper/chromapper`
- Core: 隣接ScriptMapperCSharp、commit `9e15ab3509d3793f4cac7fb5757ae2b389244875`、DLL SHA256 `FE99D8B7311719292EC6F103AC52FED346AD32119F20DE9A3A551096FD4CA5E1`
- 075f7bbの配置記録は `artifacts/deployment-075f7bb-20260927-142602/deployment.json`。B21-1の配置結果は `artifacts/refactoring/B21-1-20260927/deployment.json` を確認し、現物hashと照合する。
- B21-1修正版package: `artifacts/refactoring/B21-1-20260927/package.zip`。DLL SHA256 `290C1B40BCDBFF4E32A5D76CF2D2B1FB90CBE3FCBAAD5256A4C2F892BA1ED4B5`。配置前後の実測はdeployment.jsonを参照。
- 2026-09-26の中断時stage保全: `artifacts/refactoring/resume-20260926-9bd4f91/`。
- 作業stage: `C:/Users/Ryuichi/.codex/visualizations/2026/09/23/01a0ce09-66e7-7303-83ad-7c2d5a324228/refactor-next`。過去版・使い終わったspecを含むので一括コピー・再実行しない。
- 現在の再実行は追跡済み `tools/RunRefactoringChecks.ps1` / `tools/CheckPackage.ps1` とtests/READMEに従う。既存成果物を上書きせず新しい出力directoryを使う。

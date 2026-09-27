# CameraMovement リファクタリング再開メモ

更新: 2026-09-27。B09-4からの再開作業をB20まで実施し、ローカルの修正・自動検証・小ブロックごとのコミットが完了しました。**次は必要なユーザー実機確認です。B09-4からやり直さないでください。**

## 最初に確認するもの

- 対象: `D:/PROGRAM/C#/ScriptMapper/ChroMapper-CameraMovement`
- ブランチ: `refactor/cameramovement-incremental`
- 現在地は `git status --short` と `git log -5 --oneline` で確認。B20-4が文書と全ファイル照合の区切り。未コミット作業を捨てるreset/checkoutは行わない。
- [最終確認と残件](RefactoringReview.md)、[開発案内](DevelopmentGuide.md)、[検証手順](../tests/README.md)、[計画](RefactoringPlan.md)、[実施記録](RefactoringProgress.md)、[全ファイル一覧](RefactoringCoverage.csv)が一次資料。
- ブロックごとの結果は `docs/refactoring/`、詳細ログは `artifacts/refactoring/`。結果記録は履歴で、過去の「未修正」を現在の状態と取り違えない。

## 継続する承認・制約

- 承認済み範囲は、小ブロックごとの修正 → 関連検査 → 差分レビュー → 日本語箇条書きのローカルコミット。既に承認された通常コミットは繰り返し確認しない。
- 今回は **サブエージェント禁止・DLL配置禁止**。禁止を変える新しい指示がない限り継続。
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

## 次の進め方

1. ユーザーの実機結果が届いたら、再現条件・ログ・対象commitと照合する。
2. 問題があれば責務1つに絞り、再現 → 修正 → 関連検査 → ローカルコミットの順で進める。
3. DLL配置が明示的に指示された場合のみ、ChroMapperをユーザーが終了した後で、対象commitのpackageを作成しSHA256を照合して配置する。アプリを自動終了・起動しない。
4. 必要な実機結果が揃った時点で計画全体の完了判定を更新する。現状の完了表現は「実装・自動検証完了、実機確認待ち」。

継続依頼の例:
「RefactoringResume.mdとRefactoringReview.mdを読み、今回の実機確認結果に対応してください。引き続きサブエージェントは禁止し、修正ごとに検証・コミットしてください。DLL配置は指示するまで行わないでください。」

## 環境と保全

- MSBuild: `C:/Program Files/Microsoft Visual Studio/18/Community/MSBuild/Current/Bin/MSBuild.exe`
- dotnet: 10.0.401
- 検証Unity: `C:/Program Files/Unity/Hub/Editor/2021.3.45f2/Editor/Unity.exe`
- 隔離project: `C:/Users/Ryuichi/.codex/visualizations/2026/09/23/01a0ce09-66e7-7303-83ad-7c2d5a324228/UnityInputValidation`
- host: `C:/TOOL/ChroMapper/ChroMapper/chromapper`
- Core: 隣接ScriptMapperCSharp、commit `9e15ab3509d3793f4cac7fb5757ae2b389244875`、DLL SHA256 `FE99D8B7311719292EC6F103AC52FED346AD32119F20DE9A3A551096FD4CA5E1`
- 配置先DLLは開始時の `3615FDE95A99470E8E58A6A2533403F55ECD716A411C44EF783923B92DFB6DFD` のまま。
- 最新package: `artifacts/refactoring/B20-2-20260927/package.zip`（作成のみ、未配置）。B20-3以降は検査/文書だけで製品ソースは同じ。
- 2026-09-26の中断時stage保全: `artifacts/refactoring/resume-20260926-9bd4f91/`。
- 作業stage: `C:/Users/Ryuichi/.codex/visualizations/2026/09/23/01a0ce09-66e7-7303-83ad-7c2d5a324228/refactor-next`。過去版・使い終わったspecを含むので一括コピー・再実行しない。
- 現在の再実行は追跡済み `tools/RunRefactoringChecks.ps1` / `tools/CheckPackage.ps1` とtests/READMEに従う。既存成果物を上書きせず新しい出力directoryを使う。

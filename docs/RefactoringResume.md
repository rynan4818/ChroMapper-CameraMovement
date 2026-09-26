# リファクタリング再開メモ

2026-09-27、ユーザー指示でB09-4から再開。今回はサブエージェント禁止・DLL配置禁止。B09-4～B12の整理・自動検証・小ブロックごとのコミットが完了。B12-4製品コミットはda36251、B12-5で全5系統とSpline追加検査が成功。次はB13（Avatar）からB20。最新結果はRefactoringProgress.mdを参照。以下は2026-09-26中断時の履歴で、現在の進捗ではない。

## 最初に確認するもの

- 対象: `D:/PROGRAM/C#/ScriptMapper/ChroMapper-CameraMovement`
- ブランチ: `refactor/cameramovement-incremental`
- 最後の実装コミット: `9bd4f91227ba4fcab40c6e8c8a255144c50f4349`（B09-3、小数解析修正）。
- このメモを保存する次のコミットは中断準備の文書だけ。再開時にHEAD・branch・statusを確認する。reset/checkoutで作業を捨てない。
- [承認済み計画](RefactoringPlan.md)、[実施記録](RefactoringProgress.md)、[全ファイル対象一覧](RefactoringCoverage.csv)、[開発案内](DevelopmentGuide.md)、[各ブロック結果](refactoring/)が一次資料。
- 中断直前は製品・テストの未コミット変更なし。並行agentをすべて停止済み。検証用Unity/専用Python子processの残留なしを確認。

## 継続する承認・制約

- 計画は承認済み。小ブロック単位の修正→関連検査→差分レビュー→簡潔な日本語箇条書きメッセージでのローカルコミットを継続する。新しい会話でも最初から計画確認をやり直さない。
- 実施するGit操作は具体的に説明する。通常のブロックコミットは既に承認された運用。push/merge/reset/公開は行わない。
- **ユーザーは2026-09-26に「今は配置せず作業を続行」と回答。DLL配置は行わない。** 実ChroMapperの起動・再起動・操作も行わない。実機確認はユーザー担当。
- 新規UIの文字列は簡単な英語。hover説明は最小限、パネル内表示を優先。
- 他repo/Core/ホストソースを変更しない。対象repoが書込許可root外の場合は通常どおりツールの昇格審査を使う。
- 自動検証の成功を実機UI/URP/他プラグイン/外部機器の検証済みとは扱わない。
- 機械的抽出と挙動修正を別コミットにする。観測した既存問題を無断で「問題なし」にしない。

## 完了地点と次の一手

B00～B08の自動検証が完了。B09-1 pose変換分離、B09-2時刻進行分離、B09-3 EndPos/EndRot小数解析修正まで完了。実機確認は未完了。

直近コミット:

| ブロック | コミット | 内容 |
| --- | --- | --- |
| B06-4 | 3839875 | Easing境界、5系統の節目検査 |
| B07-1 | 7d0f5bc | Freeze依存ファイル読み込み |
| B07-2 | b83d14e | frozen/current stamp共通組立 |
| B07-3 | 78be209 | ScriptMapperSerializationCopy分離 |
| B08-1 | e5663cc | 同期保存確定をCommitSavedJobへ |
| B08-2 | 30b8bfe | job専用GenerateSnapshotJobAsync |
| B08-3 | 68c3ac1 | Python子process/Logger/Watcher境界 |
| B09-1 | 03f8a35 | ReadMovementPoseと固定値回帰 |
| B09-2 | 474fb85 | UpdateMovementProgress |
| B09-3 | 9bd4f91 | 正規化前の重複raw parse2行削除 |

**次はB09-4の頭方向追従修正。まだ実装していない。**

現行の `CameraPlus/CameraMovement.cs` ではfull TurnToHeadのlookRotationを後続Euler代入で上書きし、horizontalの場合は両方のtransform代入を通らず位置も更新されない。B09-1/2の隔離Unityで再現済み。B09-3時点のCameraPlaybackChecks末尾2個は、その誤動作をOBSERVE＋assertで固定している。

予定する最小修正は `if (!(turnToHead && turnToHeadHorizontal))` を `if (!(turnToHead && !turnToHeadHorizontal))` に変更すること。fullはlookRotationを保持、horizontalは補正したyawと位置を適用、通常再生は従来どおり。方向計算・offset・scaleは変更しない。先に現行ソースで妥当性を再確認し、旧誤動作assertを正常期待へ更新する。full/horizontal×normal/独立preview、main/FOV非変更、horizontalのpitch/roll保持を6～8項目で検査する案。既存fixtureの位置(10,15,1)、方向(95,97,92)を固定値として使用できる。追加fixture作成中のagentは停止したため、完成を前提にしない。

B09-3の8文化圏/小数点検査を古いstageのCameraPlaybackChecksで上書きしない。修正成功後にB09-4単独コミット、MovementScriptJson（DTO契約）とTransitionInput（既存変換境界）の維持理由を対象一覧へ記録しB09を閉じる。

## 検証基準

最新の適用結果（同じ時点に全系統を一括再実行した意味ではない）:

| 検査 | 最新成功 | 場所 |
| --- | --- | --- |
| CommandCheckNative | 31,346 | B09-3/after |
| InputNative | 598 | B06-4/milestone |
| BookmarkNative | 73 | B06-4/milestone |
| ScriptMapperInputs | 127 | B08-2/integration |
| ScriptMapperRuntime | 125 | B08-3/verification-handle |
| Core Regression | 285,447 assert・162 Python golden fixtures | B07-3/core |
| Core SnapshotRegression | 標準smoke成功 | B07-3/core |

ログはrepoの `artifacts/refactoring/<Block>-20260926/<Phase>/`。ブロックJSONにも前後結果がある。Core goldenは既存データの照合で、Pythonの全corpus再生成ではない。

ビルドは旧Release→SDK Rebuild→testの順。旧経路は既存の言語問題のため `LangVersion=latest` を明示する（恒久整理はB20）。すべて `DeployToChroMapper=false`。標準設定の旧buildも成功すると言わない。

- MSBuild: `C:/Program Files/Microsoft Visual Studio/18/Community/MSBuild/Current/Bin/MSBuild.exe`
- dotnet: 10.0.401
- Unity: `C:/Program Files/Unity/Hub/Editor/2021.3.45f2/Editor/Unity.exe`
- 隔離project: `C:/Users/Ryuichi/.codex/visualizations/2026/09/23/01a0ce09-66e7-7303-83ad-7c2d5a324228/UnityInputValidation`
- host: `C:/TOOL/ChroMapper/ChroMapper/chromapper`
- Core: `D:/PROGRAM/C#/ScriptMapper/ScriptMapperCSharp`、HEAD `9e15ab3509d3793f4cac7fb5757ae2b389244875`。今回ソース変更なし。
- Core DLL SHA256: `FE99D8B7311719292EC6F103AC52FED346AD32119F20DE9A3A551096FD4CA5E1`

隔離Unityは同一projectのため直列実行。InputNative/BookmarkNativeはPlayMode、CommandCheckNative/ScriptMapperInputsはEditMode。RuntimeはUnityに渡さずnet48 exeを直接実行。SDK test projectをbuildするだけでは実行済みにならない。

## 保全した再開用ファイル

元stage:
`C:/Users/Ryuichi/.codex/visualizations/2026/09/23/01a0ce09-66e7-7303-83ad-7c2d5a324228/refactor-next`

中断時のコピー:
`artifacts/refactoring/resume-20260926-9bd4f91/staging/`

manifest:
`artifacts/refactoring/resume-20260926-9bd4f91/manifest.csv`

コピーはGit対象外のローカル保全。元stageも削除しない。**stageには過去版が多数含まれるので一括で製品へコピーしない。** 古いedit/recordスクリプトの再実行もしない（履歴を作り直さない）。

再利用する主なスクリプト:

- `validate-block.ps1 -Block B09-4 -Phase after -Tests CommandCheckNative`: 旧→SDK→test buildと隔離Unity。製品変更なしの前検査には `-TestsOnly`。再試行は別Phaseにして失敗ログを保持。
- `validate-runtime.ps1 -Block ... -Phase ...`: 旧→SDK→Runtime build/run。`-TestsOnly`対応。
- `record-next.ps1 -SpecPath <新規record-spec.json>`: baseline/clean index/console/Corehash/coverage確認→記録→指定ファイルのみcommit。既存specは過去用。新規ブロックごとにspecを作成する。
- `record-b09-3.json` と `progress-b09-3.md` は最近の例。recordは実際のPASS後のみ使う。
- Program.cs等の既存BOMを維持する。PowerShell文字列の改行/quoteに注意し、差分が全面整形になっていないか確認。
- coverage照合時は `git -c core.quotepath=false ls-files`。日本語pathをquoted状態で比較しない。

## 次ブロックの下準備（未実行）

- **B10**: `CameraModeLifecycleChecks.cs`、32項目予定。InputNative.PanelsのTextInputInteractionChecks直後に `Run(Check, Keys)`。Deactivate/Shutdown/held canceled/他モード再enable/Dispose/Forget/Orbit marker、CursorはprefixでOS操作を止める。静的相互レビュー済み、未ビルド・未実行。最新SHAはmanifest参照。
  - Default/Plusは各Deactivate/Shutdownのflag・入力値初期化だけResetTransientInputへ。wasActive取得→初期化→Disable順を保持。
  - Orbitは起動時distance/azimuth/altitudeをInitializeOrbitCoordinatesへ。canOrbitCamera=true後・他mode停止前を保持。
  - Main/Sub/LayoutとFOV書込先は別条件。CameraControlUIのPaste/Copyを共通parseで仕様変更しない。Target/UI専用fixtureは調査途中。
  - held Shutdownのcanceledからpeer再有効化する可能性をfixtureがOBSERVEする。元版の実測前に不具合と断定しない。
- **B11**: `SplineOutputChecks.cs` 22項目と `SplineLifecycleObservations.cs` 2項目＋観測。InputNativeのPlayMode末尾で順にRun(Check)。EditModeでは元のmaterial/Destroy経路に固有エラーが出るのでCommandCheckNativeへ入れない。静的相互レビュー済み、未ビルド・未実行。
  - 出力1blockの組立だけAppendBlockCommandへ、点列生成だけBuildPathLinePointsへ。書式・q丸め・cnct端点guide・21点/segment・sync扱いを保持。
  - parse途中例外時に未登録handleが残る候補、Material寿命、uppercase/dotted flags・culture非対称を観測予定。Material同期観測はframe終端での解放完了の証明ではない。UI Start/Complete/Cancel検査は別途必要。
- **B12**: previewEveはpublic 9要素ValueTuple。structへ型変更せずtuple要素名追加＋ItemN参照置換が最小。Enter/Exit(false)の退避復元・二重Exit・public ItemN互換を8～12項目で前検査する案。fixture作成途中で停止。
  - Updateの時刻変化/巻戻し20行のみhelper化候補。camera→movement→VRM reset、Bookmark→Camera→Movement→VRM→counter→OSC順を保持し、CurrentSecondsの評価回数をまとめない。
  - Start/Reloadの一括抽出は避ける。既存CameraIsolationは統括Start/Reloadの検証ではない。
- B13～B20は承認済み計画に従う。B12・B19で5系統の節目検査。実機確認待ちから独立する範囲のみ続ける。

## 残すべき既知問題・注意

- **B19で修正**: UI.inputEndEditとinputSelectが両方trueの終了で、ReleasePluginActionMapLocksForShutdown→ResetTransientStateForShutdown(false)後にもUI/UITextInput/Default/Plus/Orbitのnative blockerが各1残る。B04 InputQueueChecksのOBSERVEで元版・抽出後とも確認。ForeignOwnerは維持すべき。通常終了は正常。単なる予定ではなく再現済み。
- B14: MovementPlayerUI CancelがmovementFileName backupをOptions.saberFileNameへ戻す候補。B02で記録済み、未修正。
- B19未実測候補: OnDestroyのoscController未初期化、Start待機後接続と終了の競合、MovementPlayerLoad fault時active復帰、破棄済cameraのpreview復元例外が後続解除を中断。未確認を確定bugにしない。
- B05 overlayのURP renderer/pipelineが隔離projectにないため実表示未検証。B06 RenderTexture depthは24要求に対し32を実測（native format選択）。テストは24/32を認める。
- インストール済DLL SHA256は開始時の `3615FDE95A99470E8E58A6A2533403F55ECD716A411C44EF783923B92DFB6DFD` のまま。B07-3確認用packageは作成のみで配置せず、最新のB09修正も含まない。

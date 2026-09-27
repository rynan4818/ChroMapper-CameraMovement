# リファクタリング実施記録

作業ブランチ: `refactor/cameramovement-incremental`

[計画](RefactoringPlan.md) / [対象一覧](RefactoringCoverage.csv) / [最終確認と残件](RefactoringReview.md)

2026-09-27更新: B00～B20の実装・自動検証を完了。実機確認は未完了。現在の再現手順は[検証案内](../tests/README.md)、作業状態は[再開メモ](RefactoringResume.md)を参照。以下は時系列の履歴であり、過去の未修正・予定・言語指定の記述を現在の状態と取り違えない。

2026-09-26に計画と、各小ブロックの検証後にローカルコミットする運用の承認を受けた。各ブロックのコミットを復帰先とし、未確認の変更を後続ブロックへ重ねない。復旧が必要になった場合も、未コミット作業を保全し、対象コミットと操作を説明する。

## B00 — 変更前の基準取得（2026-09-26）

状態: 基準取得完了。旧形式ビルドの既存問題1件は、下記の明示条件で切り分け済み。

復帰先コミット: `1b69863b9e6ddd1da9ada80ec7d5644dd8e21c68`（計画・基準記録のみ、製品コード変更なし）。

製品ソースは開始コミット `e82b6d0b47160e64459771101fd1b6ba80351755` のまま。テストやcsprojも変更せずに実施した。依存DLLと成果物のSHA-256、環境、各結果は [B00-Baseline.json](refactoring/B00-Baseline.json) に保存した。

| 検証 | 結果 |
| --- | --- |
| SDK形式 Release Rebuild | 成功、警告0・エラー0 |
| 旧形式 Release Rebuild（既定の言語設定） | 既存のCS0136で失敗。下記参照 |
| 旧形式 Release Rebuild（LangVersion=latest） | 成功、警告0・エラー0 |
| テスト5プロジェクトのReleaseビルド | 全成功、各警告0・エラー0 |
| ScriptMapperRuntime / .NET Framework | 60シナリオ成功 |
| ScriptMapperInputs / 隔離Unity EditMode | 80項目成功 |
| BookmarkNative / 隔離Unity PlayMode | 29項目成功 |
| CommandCheckNative / 隔離Unity EditMode・D3D11 | 31,063項目成功 |
| InputNative / 隔離Unity PlayMode・D3D11 | 106項目成功。UI生成中のエラー監視も通過 |
| Package / ILRepack / ZIP | 生成成功。実行用ChroMapperへの配置なし |
| SDK・旧形式・結合DLLのメタデータ | 版1.14.1.4と3つの製品resourceを確認。結合DLLはScriptMapper.Coreへの外部参照なし |

すべてのNative検査でUnityの終了コードと検査側の`exit.txt`が0、consoleのPASSを確認した。これらは未結合SDK DLLを用いた隔離検査であり、結合DLLの実ホストロードや実ChroMapperの操作は検査していない。描画画像も隔離環境の合成UIである。

### 既存問題と環境ログ

- **旧形式の言語設定**: `BookmarkMenuUI.cs:173` のラムダ引数`check`と217行の外側ローカル変数`check`が、言語指定なしの旧csprojではCS0136になる。SDK形式は`LangVersion=latest`を指定済み。旧形式にもコマンドラインで同じ指定を与えると成功した。B00ではソース・csprojを変更せず、この条件付き成功を基準にする。恒久的なビルド設定の整理はB20で扱う。
- **隔離Unityの開始時**: Licensing Clientの署名検証・access tokenに関するログがあるが、その後ライセンス更新・entitlement解決が成功し検査が実行された。BookmarkNativeとInputNativeのPlayMode移行時には、以前から記録されている`Unrecognized InputUpdateType: Editor`も出ている。起動ログが無エラーだったという意味の成功ではない。
- ScriptMapper.Coreの回帰テスト2系統は、今回の小さいUI共通化には直接関係しないため未実行。B07/B08で実行する。

### 保存した結果

ローカルの詳細記録はリポジトリ内 `artifacts/refactoring/B00-20260926/`。Git対象外の生成物であり、環境と要約・ハッシュは上記JSONへ記録した。

- `build-sdk.log`、`build-legacy.log`、`build-legacy-latest.log`、`build-<テスト名>.log`
- `runtime-result.txt`、`<テスト名>-unity.log`、`validation-<テスト名>/console.txt`と`exit.txt`
- `validation-CommandCheckNative/preview-range.png`、`validation-InputNative/`の4画像
- `environment.json`、`assembly-metadata.json`、`msbuild-version.txt`
- `unmerged/`、`package/Plugins/ChroMapper-CameraMovement.dll`、`package.zip`

### 再現コマンド

PowerShellでリポジトリを作業ディレクトリにする。結果フォルダは実行ごとに新しく作成し、既存の結果を上書きしない。

```powershell
$repo = 'D:/PROGRAM/C#/ScriptMapper/ChroMapper-CameraMovement'
$chro = 'C:/TOOL/ChroMapper/ChroMapper/chromapper'
$hostManaged = "$chro/ChroMapper_Data/Managed"
$resultRoot = Join-Path $repo ('artifacts/refactoring/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$msbuild = 'C:/Program Files/Microsoft Visual Studio/18/Community/MSBuild/Current/Bin/MSBuild.exe'
New-Item -ItemType Directory -Path $resultRoot -ErrorAction Stop | Out-Null
Set-Location -LiteralPath $repo

dotnet build build/Release.csproj -c Release -t:Rebuild "-p:ChroMapperDir=$chro" -p:DeployToChroMapper=false -p:NuGetAudit=false -p:RestoreForce=true
if ($LASTEXITCODE -ne 0) { throw 'SDK build failed' }

dotnet msbuild build/Release.csproj -t:Package -p:Configuration=Release "-p:ChroMapperDir=$chro" -p:DeployToChroMapper=false "-p:PackageDirectory=$resultRoot/package" -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) { throw 'Package failed' }

& $msbuild ChroMapper-CameraMovement/ChroMapper-CameraMovement.csproj -restore -t:Rebuild -p:Configuration=Release -p:Platform=AnyCPU "-p:ChroMapperDir=$chro" -p:DeployToChroMapper=false -p:NuGetAudit=false -p:LangVersion=latest
if ($LASTEXITCODE -ne 0) { throw 'Legacy build failed' }

# 旧形式が共有Core出力を再生成するため、検査用DLLは最後にSDKで揃える。
dotnet build build/Release.csproj -c Release -t:Rebuild "-p:ChroMapperDir=$chro" -p:DeployToChroMapper=false -p:NuGetAudit=false -p:RestoreForce=true
if ($LASTEXITCODE -ne 0) { throw 'Final SDK rebuild failed' }

foreach ($test in @('ScriptMapperRuntime','ScriptMapperInputs','BookmarkNative','CommandCheckNative','InputNative')) {
    dotnet build "tests/$test/$test.csproj" -c Release "-p:Host=$hostManaged" -p:DeployToChroMapper=false -p:NuGetAudit=false -p:RestoreForce=true
    if ($LASTEXITCODE -ne 0) { throw "Test build failed: $test" }
}
& ./tests/ScriptMapperRuntime/bin/Release/net48/ScriptMapperRuntime.exe
if ($LASTEXITCODE -ne 0) { throw 'Runtime checks failed' }
Compress-Archive -LiteralPath "$resultRoot/package/Plugins" -DestinationPath "$resultRoot/package.zip"
```

旧形式の既定設定での失敗を再現する場合は、上記MSBuildから`-p:LangVersion=latest`だけを省く。今回のMSBuildは18.10.1.42706、dotnet SDKは10.0.401。

隔離Unityプロジェクトの準備は [InputNativeの手順](../tests/InputNative/README.md) に従う。今回使用したプロジェクトは `C:/Users/Ryuichi/.codex/visualizations/2026/09/23/01a0ce09-66e7-7303-83ad-7c2d5a324228/UnityInputValidation`。Runnerは追跡中の`UnityRunner.cs.txt`と同じSHA-256で、導入済みInput/InputSystem/UI/TMPの4 DLLも現在のホストと一致する。

```powershell
$unity = 'C:/Program Files/Unity/Hub/Editor/2021.3.45f2/Editor/Unity.exe'
$unityProject = 'C:/Users/Ryuichi/.codex/visualizations/2026/09/23/01a0ce09-66e7-7303-83ad-7c2d5a324228/UnityInputValidation'
foreach ($test in @('ScriptMapperInputs','BookmarkNative','CommandCheckNative','InputNative')) {
    $unityArgs = @('-batchmode','-force-d3d11','-projectPath',('"' + $unityProject + '"'),
        '-executeMethod','InputValidation.Run','-cameraRepo',('"' + $repo + '"'),
        '-cameraHost',('"' + $hostManaged + '"'),'-cameraOutput',('"' + $resultRoot + '"'),
        '-cameraTest',$test,'-logFile',('"' + "$resultRoot/$test-unity.log" + '"'))
    if ($test -in @('ScriptMapperInputs','CommandCheckNative')) { $unityArgs += '-cameraEditMode' }
    $process = Start-Process -FilePath $unity -ArgumentList $unityArgs -PassThru -Wait -WindowStyle Hidden
    $resultDir = Join-Path $resultRoot "validation-$test"
    $testExit = (Get-Content -Raw -LiteralPath "$resultDir/exit.txt" -ErrorAction Stop).Trim()
    $console = Get-Content -Raw -LiteralPath "$resultDir/console.txt" -ErrorAction Stop
    if ($process.ExitCode -ne 0 -or $testExit -ne '0' -or $console -notmatch 'PASS ') {
        throw "Native checks failed: $test"
    }
    $console
}
```

同じ隔離プロジェクトは順番に使用する。`-quit`はRunnerの完了前に終了し得るため付けず、Runner自身の終了を待つ。描画検査には`-nographics`を付けない。実行用ChroMapperは起動しない。

## B01-1 — Tooltip除去の共通化（2026-09-26）

状態: 実装・自動検証完了。開始点はB00のコミット`1b69863`。

### 変更した責務

`BookmarkCommandEditor`と`EasingPicker`がそれぞれ持っていた、同一のTooltip除去処理を削除し、既存の`UI.RemoveTooltips`を呼ぶようにした。製品の差分は2ファイル、6行追加・22行削除。共通メソッド本体・公開API・テスト・csprojは変更していない。

- Bookmark側の5箇所は、Transition、Status、Restart、Before/After入力と増減ボタンという従来の対象を維持。
- Easing側はUI構築後のPicker Rootを対象にする従来の1箇所を維持。
- 非表示の子を含む全件取得、即時の無効化、PlayModeではDestroy、それ以外ではDestroyImmediateという順序を保持。
- 診断lampのTooltipは従来どおり残す。エディターRoot全体へ除去範囲を広げていない。

### 検証結果

| 検証 | B00 | B01-1 |
| --- | --- | --- |
| SDK Releaseビルド | 警告0・エラー0 | 警告0・エラー0 |
| 旧形式 Releaseビルド（LangVersion=latest） | 警告0・エラー0 | 警告0・エラー0 |
| CommandCheckNative / EditMode・D3D11 | 31,063項目成功 | 31,063項目成功 |
| InputNative / PlayMode・D3D11 | 106項目成功 | 106項目成功 |

関連テスト2本のReleaseビルドも警告0・エラー0。両検査のUnity終了コード・検査側exitは0。非表示の子のTooltip除去、診断lampの保持、Easing/Power/Drift、Before/After部品、設定パネルの入力・描画を既存検査で確認した。差分の別担当レビューでも指摘なし。

設定パネルの通常表示・詳細表示のPNG4枚はB00とSHA-256が一致。ミニプレビュー画像は640×570のうち1,683画素に最大1/255のRGB差があり、完全一致とは扱わない。画像を目視確認し、既存のレイアウト・カメラ数値・clip・描画検査も通過した。基準と同じ隔離環境での確認であり、実ChroMapperの操作確認ではない。

今回の差分に関係しないRuntime・Inputs・BookmarkNativeの再実行、パッケージの再生成、実環境への配置は行っていない。これらの変更前基準はB00に保持する。実アプリ確認は計画のB06の区切りにまとめる。

詳細ログ・画像は `artifacts/refactoring/B01-1-20260926/`。最終結果の要約とハッシュは [B01-1-Result.json](refactoring/B01-1-Result.json) を参照する。再現手順はB00と同じ配置無効のビルドと、CommandCheckNative/EditMode・InputNative/PlayModeを使用する。旧形式ビルドの言語指定条件と隔離Unityの開始時ログはB00と同じ扱いとする。

### ビルド順による依存DLL差の切り分け

初回の比較でScriptMapper.Core DLLのhash差を検出した。SDKのRoslyn 5.9.0と旧形式のRoslyn 5.10.0が共有bin/objを生成するためで、Coreソース・公開属性・参照先と521メソッドのIL/locals/例外ハンドラーは同一、差はMVID・時刻・PDB識別情報の72 byteだった。

比較条件を固定するため、旧形式ビルドの後にSDK Rebuildを実施し、CoreのSHA-256がB00と同じ`FE99D8B7311719292EC6F103AC52FED346AD32119F20DE9A3A551096FD4CA5E1`になることを確認してから関連2検査を再実行した。最終結果は`sdk-final/`に保存する。上の再現手順にも、最後にSDK Rebuildする手順を反映した。Coreのソース・csprojは変更していない。

次の小ブロック: **B01-2 — BookmarkのQuickCommand重複整理**。B01全体や後続領域は未完了。

## B01-2 — QuickCommandのクリック処理を共通化（2026-09-26）

状態: 実装・自動検証完了。開始点はB01-1のコミット`3751b65`。

BookmarkMenuUIの5ボタンで重複していた登録・追記をprivate ApplyQuickCommandへ移した。ボタン名、配置、公開フィールド、設定の6フィールドは維持する。設定とボタンの参照はクリック時に読み、Set解除→checkbox通知→入力の取得→Trimして登録→表示更新の順序も変更しない。通常追記は入力の通知と既存のSpline停止経路を通る。

変更前に実ボタンを押すQuickCommandChecksを追加し、既存31,063項目に46項目を追加した31,109項目が成功した。5スロットの最新値、追記、通知回数、登録順、空白登録、他スロット不変、設定・入力・listenerの後始末を確認する。同じ検査が変更後も31,109項目成功。InputNativeも106項目成功した。

新旧Releaseビルド（旧形式はLangVersion=latest）と関連2テストのビルドは警告0・エラー0。旧形式の後にSDK Rebuildを行い、Core DLLがB00のSHA-256と一致した状態で検証した。別担当の差分レビューは指摘なし。詳細は [B01-2-Result.json](refactoring/B01-2-Result.json)、ログは `artifacts/refactoring/B01-2-20260926/{before,after}`。

検査は隔離Unity上の結果であり、実ChroMapperの操作・配置・package生成は行っていない。導入済みDLLのSHA-256は変更前と一致。次は **B01-3 — テキスト入力の生成と操作登録の分離**。

## B01-3 — 入力欄の生成と操作登録を分離（2026-09-26）

状態: 実装・自動検証完了。開始点はB01-2のコミット`0fe4d55`。B01の小さいUI重複整理は完了。

UI.AddTextInputから、選択・選択解除・編集終了とfocusMoveListへの登録をprivate RegisterTextInputInteractionへそのまま移した。見た目の構築と入力制御への参加箇所を分け、後続B04で追いやすくした。公開overload、onValueChangedからの登録順、roundDigits、例外、副作用は保持する。新しいクラスや一般化したUI基盤は追加しない。

新旧Release（旧形式はLangVersion=latest）と関連2テストのビルドは警告0・エラー0。隔離UnityでCommandCheckNative 31,109項目、InputNative 106項目成功。同一処理の移動なので既存検査を再利用した。ログは `artifacts/refactoring/B01-3-20260926/after`、ハッシュ等は [B01-3-Result.json](refactoring/B01-3-Result.json)。実アプリ操作・配置・package再生成は未実施。

### B01で確認の結果、現状維持とした箇所

- AddButton / AddLabel / AddCheckbox / AddDropdown / MoveTransformは既に小さい責務であり、追加factoryへ分ける利益が小さいため維持する。
- Slider / Toggle系の差は用途や通知の違いがある。画面固有labelにもanchor、richText、raycastの差があり、見かけの類似だけで統合しない。
- PackageExportの行生成は出力操作との検査が必要なため、担当のB18で評価する。
- UI.cs全体の入力状態・終了処理は未完了。B04 / B19で扱う。Bookmark本体・エディターの責務も各担当ブロックに残す。

次は **B02-1 — Optionsの保存モデルと読み書き境界の分離**。既存ファイル形式と不正値の処理を変更前に検査する。

## B02-1 — Optionsの読み書き境界を分離（2026-09-26）

状態: 実装・自動検証完了。開始点はB01-3のコミット`c84f5d6`。

Optionsは公開フィールド・既定値・singleton・既存のSettingLoad/SettingSave入口を保持し、ファイル読込とJSON変換をinternal OptionsPersistenceへ移した。旧形式csprojにも新規ソースを登録した。公開instance fieldの列挙順、全値をJSON文字列で保存する形式、CurrentCultureでの数値変換、不正項目だけを既定値にする処理、I/O例外と親directory未作成の動作を維持する。異なる失敗方針を持つMovement設定との統合はしない。

変更前にOptionsPersistenceChecksを追加し、公開API経由で一意temp directoryだけを使用する。Unity/Monoでreadonlyパスを差し替え、reflectionと通常読取を確認し、sentinelを製品readerで取得できた場合だけwriter検査へ進む。finallyでパス・singleton・Culture・ログ購読を復元する。実際の設定ファイルをfixtureとして使わない。

49項目を追加し、変更前後ともCommandCheckNative **31,158項目成功**。欠損、未知/不正/null/コンテナ、JSONルート、parse失敗、read/write lock、保存前のnull例外、親directoryなし、全field schema、文字列escape、en-US/de-DE往復を確認した。意図したfield変換エラー4件は期待ログとして識別し、それ以外のError/Exceptionは失敗扱いにする。

新旧Release（旧形式はLangVersion=latest）とテストのビルドは警告0・エラー0。Core DLLはB00と同一。詳細は [B02-1-Result.json](refactoring/B02-1-Result.json)、ログは `artifacts/refactoring/B02-1-20260926/{before,after}`。今回の製品差分は入出力移動だけなので、他の検査系統の再実行は行わない。実ChroMapperの操作・設定変更・配置は行っていない。

次は **B02-2 — MovementPlayerOptionsの読み書き境界**。不正値で全設定が初期化され、その後のfieldは反映される既存動作を別に固定する。

## B02-2 — MovementPlayerOptionsの読み書き境界を分離（2026-09-26）

状態: 実装・自動検証完了。開始点はB02-1のコミット`cd62680`。

公開の4フィールド、SettingLoad/SettingSave、譜面からのパス取得を維持し、反射変換とファイルI/OをMovementPlayerOptionsPersistenceへ移した。path取得のdelegateを渡し、存在確認・読込・保存の各箇所で従来と同じタイミングに譜面パスを参照する。旧形式csprojにも登録した。

Optionsと異なり、不正fieldで新しい既定モデルに戻してから後続fieldを読む。列挙はJSONの順ではなくGetMembersの順である。保存は親directoryを作成してから全fieldを文字列へ変換する。これらを一律な共通serializerへ統合せず、専用クラスに残した。

inactive譜面fixtureと一意temp directoryによる62項目を追加し、製品変更前後ともCommandCheckNative **31,220項目成功**。欠損/部分/未知/null、field順と複数不正値、全値stringのJSON、escape、en-US/de-DE往復と交差読込、overwrite、parse/排他lock/親directory・対象への保存失敗、null変換前の親directory作成を確認。fixtureはsingleton・Cultureをfinallyで復元する。

新旧Release（旧形式はLangVersion=latest）とテストのビルドは警告0・エラー0。CoreはB00と同じhash。詳細は [B02-2-Result.json](refactoring/B02-2-Result.json)、ログは `artifacts/refactoring/B02-2-20260926/{before,after}`。実譜面・実設定への書込、ChroMapper操作・配置は行っていない。

別件として、MovementPlayerUIのCancel時にsaberFileNameへmovementFileNameのbackupを代入する既存候補を確認した。今回の保存境界の分離には混ぜず、UIを扱うB14で再現・修正を検討する。

次は **B02-3 — InputSettingsの読み書き境界**。一時ファイル置換とbackup、旧キーからのfallbackはそのまま維持する。

## B02-3 — InputSettingsの読み書きを分離（2026-09-26）

状態: 実装・自動検証完了。開始点はB02-2のコミット`5598fa3`。

InputSettingsは既定値・Copy・Validate・Current・Applyを保持し、Load/Saveだけをinternal InputSettingsPersistenceへ移した。既存入口は委譲し、呼出側を変更しない。旧形式csprojに新規ソースを登録した。

JSONのVersion/Bindings rootによる全体エラー、個別binding/ruleのfallback、CoreRules rootがobject以外の場合の無視、既読値の保持をそのまま残す。保存はValidate→親作成→一時ファイル出力→Replace/Move→temp cleanupの順序で、既存backupを維持する。

一意のfixture directoryだけを使う72項目を追加し、変更前後ともInputNative **178項目成功**。壊れたJSON/Version/section/entry、未割当・正規化、重複bindingの読込後Validate、backupの世代とbytes、read/write lock、無効draftやdirectoryへの保存失敗、temp除去、Current・LoadWarning・legacy Options非変更を確認した。fixtureは実persistentDataPath配下を拒否する。

新旧Release（旧形式はLangVersion=latest）とテストのビルドは警告0・エラー0。CoreはB00と同じhash。ログは `artifacts/refactoring/B02-3-20260926/{before,after}`、要約は [B02-3-Result.json](refactoring/B02-3-Result.json)。実アプリ操作・配置は行っていない。

次は **B02-4 — 設定Applyの保存境界を検査可能にする**。保存先を渡すinternal overloadを設け、既存入口・成功時の反映順序は維持する。実設定を使わず、失敗時のcurrent・キー・表示の不変を確認する。

## B02-4 — 設定Applyの保存先境界を検査可能にする（2026-09-26）

状態: 実装・自動検証完了。開始点はB02-3のコミット`7e9fa38`。B02の設定責務整理は完了。

既存Apply(draft, out error)からFilePathを渡すinternal overloadを追加した。元の7行の反映処理は、保存先引数以外を維持する。外部呼出側・UIは変更しない。既定保存先FilePathの読取は既存入口でCopy前に行う形となるため、パス取得自体の例外とCopy失敗が同時に起きる場合まで評価順が同一とは扱わない。保存・current・キー・UI反映の順序は保持する。短いApply全体をサービス階層へ分けず、Copy→保存成功→current交換→Reapply→UIRefreshという順序を一か所で追えるように残す。

InputSettingsApplyChecksを追加し、InputNativeは **178→207項目成功**。有効draftを既存directoryへ保存して失敗させ、currentの参照と値、draft、キー割当、有効状態、load warning、3画面のlabelが不変であることを確認。成功時は保存完了・current交換がReapplyより先で、Reapply→UIRefreshが各1回、実F9からCtrl+F8への切替、Main/Preview/Bookmark表示更新、draftのdeep copyを確認した。Harmony観測は原処理を実行し、fixtureはaction登録・global設定・UI参照をfinallyで復元する。

新旧Release（旧形式はLangVersion=latest）は警告0・エラー0。最初の追加テストのビルドでは同名Pluginの参照違いがあり、完全修飾名へ修正後、テストビルドも警告0・エラー0。最終ログは `artifacts/refactoring/B02-4-20260926/after-fixture-fix`、製品buildは同じ親directoryの`after`。詳細は [B02-4-Result.json](refactoring/B02-4-Result.json)。

保証するのは保存失敗時の非反映であり、保存成功後にReapply/UIが例外を出した場合のrollbackは既存同様に実装しない。実persistentDataPathはfixture対象外。実アプリ操作・配置は未実施。

次は **B03 — キー設定の表示とcapture**。まず表示文字列の互換検査、次にcaptureの解放・取消・非表示時処理を小さく検査・整理する。

## B03-1 — キー定義一覧と割当モデルを分離（2026-09-26）

状態: 実装・自動検証完了。開始点はB02-4のコミット`f0443e4`。

ShortcutCatalog.csに同居していたShortcutBindingを専用ファイルへそのまま移した。キー追加先のcatalogと、割当値の正規化・検証・表示を追う場所が分かれる。型名・namespace・JSONフィールド・内部API・35件の定義は維持し、旧形式csprojにファイルを登録した。

表示変換は短く、独立helperをさらに設ける利点が小さいため、Display/Pretty本体をモデル内に残す判断とした。表示順序・空値・大文字小文字を変更する改善は混ぜない。

ShortcutDisplayChecksで35既定値のliteral path/captionと、旧記法・camelCase・mouse/device case・modifier順/重複・空/null/例外・表示による入力不変を固定。150項目を追加し、変更前後ともInputNative **357項目成功**。新旧Release（旧形式はLangVersion=latest）とテストbuildは警告0・エラー0。CoreはB00と同一hash。

記録は [B03-1-Result.json](refactoring/B03-1-Result.json)、ログは `artifacts/refactoring/B03-1-20260926/{before,after}`。実アプリ操作・配置は未実施。次は **B03-2 — capture中の押下候補取得と状態遷移の整理**。

## B03-2 — captureの候補取得と遷移判定を分離（2026-09-26）

状態: 実装・自動検証完了。開始点はB03-1のコミット`ff1d7a8`。

CaptureTickから、押下keyboard/mouseの列挙、modifier候補、通常キー候補の取得をprivate CapturePressedControlsへそのまま移した。取得したKeyboardを渡すため読取時点も維持する。captureId/armed/captured/modifierCandidate/releasePendingとUI通知の所有者はMenuのまま。状態機械全体を汎用入力フレームワークへ移さない。

InputCaptureChecksの39項目を追加し、変更前後ともInputNative **396項目成功**。開始前の押下、全解放でarmだけ行うtick、部分解放、Esc、Cancel→別行、Close/外部Hide後の非表示Tick、Shutdown即時解除、4種類の無効組合せ、modifier-onlyの2tick、keyboard/mouse/混在の優先順、BuildRows取消、draft/current非共有を確認。fixtureは入力解放と元の設定・パネル状態をfinallyで復元する。

新旧Release（旧形式はLangVersion=latest）とテストbuildは警告0・エラー0。差分の別担当レビューは指摘なし。CoreはB00と同じhash。ログは `artifacts/refactoring/B03-2-20260926/{before,after}`、要約は [B03-2-Result.json](refactoring/B03-2-Result.json)。実アプリ操作・配置は未実施。次は **B03-3 — 設定行の説明文と描画の分離**。

## D01 — 今後の開発用ソース案内（2026-09-26）

B03-2のコミット`8cf2439`を起点に、製品変更とは別の文書ブロックとして [DevelopmentGuide.md](DevelopmentGuide.md) を追加し、READMEの開発者情報からリンクした。機能8区分の入口・責務・関連検査、B02の保存/失敗方針の相違、ファイル移動時のcsproj・ソースリンク検査、実行検証の境界をまとめた。既存の承認済み作業範囲を変更する規則は追加しない。

文書内の相対リンク55件が存在することと差分を確認した。コード・build・実行結果は変更しないため、テストは再実行していない。B20の最終文書/資産レビュー全体は未完了。次の製品ブロックは予定どおりB03-3。

## B03-3 — 設定行の説明文を描画から分離（2026-09-26）

状態: 実装・自動検証完了。開始点はD01のコミット`7a3ab9c`（製品はB03-2と同じ）。B03のキー設定UI整理は完了。

ShortcutRow内の詳細文字列生成をprivate static BuildShortcutDetailsへ移した。4種の入力制限説明、100/1000ステップの参照キー、競合表示の改行は維持し、描画・高さ計算・イベント登録は元の場所へ残した。

実UIを操作するInputSettingsRowChecksの38項目を追加し、変更前後ともInputNative **434項目成功**。limitとscope、100/1000説明のdraft追従、Clear/Reset/Reset All、表示キーを含む検索とカテゴリ、展開状態・scroll・重なり、Normal/Camera個別toggle、検索に隠れた行も含むカテゴリBulk、他カテゴリ保護、current/draft非共有を確認した。fixtureは元のパネル・設定状態をfinallyで復元する。

新旧Release（旧形式はLangVersion=latest）とテストbuildは警告0・エラー0。別担当レビューも指摘なし。CoreはB00と同一hash。詳細は [B03-3-Result.json](refactoring/B03-3-Result.json)、ログは `artifacts/refactoring/B03-3-20260926/{before,after}`。実アプリ操作・配置は未実施。

### B03で現状維持とした責務

- captureの状態とglobal抑制・UI更新はMenuが一貫して所有する。押下候補のみ分け、汎用の状態機械やイベント仲介を増やさない。
- ShortcutRowとCoreRowは編集モデル・状態表示・操作可否が異なる。共通の行factoryへ統合しない。
- ApplyはB02で保存失敗・成功順・deep copy・3画面反映を検査した短い入口を維持する。
- Mainは実測幅、Previewは表示長、Bookmarkは常設4キーというlabel方針の差を残す。今回の検査は短い表示の更新を含むが、各境界幅の実機確認までは証明しない。入力/表示の手動確認はB06後にまとめる。

次は **B04-1 — 入力要求の所有者別キュー登録と送信の分離**。本体・他プラグインの入力所有を保護する前検査を追加する。

## B04-1 — 所有者別の入力要求登録と送信（2026-09-26）

状態: 実装・自動検証完了。開始点はB03-3 `604637d`。

UI.DisableAction/EnableActionの重複をQueueActionMapsへ統合し、実installerへの送信をApplyQueuedActionMapsへ分離した。ownerとmapごとの最終要求、反対キュー除去、Disable全件→Enable全件の順序、同フレームのtext選択・解除時の分岐を維持する。キューと状態の所有はUIに残す。

InputQueueChecksを追加し、変更前後ともInputNative **465項目成功**（追加31）。実installerの2件のcallbackを使い、重複要求、逆順要求、owner/map独立性、送信と適用の遅延、通常終了でのplugin owner解放と外部owner保持を確認した。prefixは観測だけで、送信本体を抑止しない。finallyで試験登録・キュー・フラグを復元する。

新旧Release（旧形式はLangVersion=latest）とテストbuildは警告0・エラー0。静的レビューも指摘なし。CoreはB00と同一hash。詳細は [B04-1-Result.json](refactoring/B04-1-Result.json)、ログは `artifacts/refactoring/B04-1-20260926/{before,after}`。null/例外経路は静的確認のみ。実アプリ操作・配置は未実施。

### 既存の終了処理の問題を再現（B19へ）

入力のend/select両フラグがtrueの状態でReleasePluginActionMapLocksForShutdown→ResetTransientStateForShutdownを行うと、5つのplugin ownerのnative blockerが各1件残る。変更前後とも同じ結果。通常フレーム用の早期returnが終了時の送信も遅延させ、Resetが未送信要求を消すため。この検査では理想の終了値をassertせず、状態とpending owner数をOBSERVEとして記録した。実機の発生頻度は未確認。終了処理B19で、他owner保護を維持した修正を別差分として扱う。

次は **B04-2 — 入力欄の数値ステップ計算とフォーカスの検査**。

## B04-2 — 数値ステップ計算と入力欄の操作（2026-09-26）

状態: 実装・自動検証完了。開始点はB04-1 `c6485af`。

UI.InputRoundの数値演算だけをprivate StepInputValueへ抽出した。parse、RoundDigits、performed/canceled、押下中の抑止、TMP代入とToStringの文化設定、5つの演算順は維持する。レビュー後、計算→InputField取得→代入の評価順も保持する2行へ調整し、after-finalで再検証した。Focus/Begin/End lockは短く所有関係が明確なため、別managerへ移さない。

TextInputInteractionChecksを追加し、変更前後ともInputNative **506項目成功**（追加41）。実AddTextInputのonSelect/onDeselect/onEndEdit、Tabのリンク・押下解除、scope限定解除、外部/非表示欄のlock解除、正負1/10/100/1000 step、AwayFromZero、RoundDigits=null、無効文字列、押下中の二重入力抑止を確認した。仮InputActionを通し、元のUI辞書・settings・culture・actionをfinallyで復元する。native callback/ownerキューは変更しない。

数値入力は現在、InvariantCultureでparseしてCurrentCultureで表示する。de-DEでは1.25→1,26の後、再度の入力がparse失敗して変更されない既存動作も固定した。このブロックは文化設定の統一を行わず、入力仕様を変える際の判断材料として記録する。

新旧Release（旧形式はLangVersion=latest）とテストbuildは警告0・エラー0。CoreはB00と同一hash。詳細は [B04-2-Result.json](refactoring/B04-2-Result.json)、最終ログは `artifacts/refactoring/B04-2-20260926/{before,after-final}`。実機IME・マウス操作は未確認、配置未実施。

次は **B04-3 — 本体キーの表示・競合判定と実行時の遮断判定の分離**。

## B04-3 — キー表示・競合判定を実行時の制限から分離（2026-09-26）

状態: 実装・自動検証完了。開始点はB04-2 `376c767`。

CoreInputPolicyのBindings/Expand/Conflictとdefault CMInputの所有をCoreInputBindingInfoへ移した。従来の入口は委譲として残し、Reason/EffectiveRule/Status/OverlapはPolicy側を維持する。iteratorの遅延実行、binding展開、警告の順序・重複排除、DisposeでCapturingを先に解除する順序は変えない。旧csprojにも新ファイルを登録した。

CoreInputBindingChecksを追加し、変更前後ともInputNative **558項目成功**（追加52）。空・単一・連続composite・Modifier/2D・override・既定path、投影値の独立性、plugin/nativeの異なるmodifier一致条件、カテゴリ、警告順、defaultと現在値の重複抑止、Dispose後のdefault再生成を確認した。private cache名には依存せず、facadeと実InputActionAssetで検査する。元host・captureをfinally復元する。

新旧Release（旧形式はLangVersion=latest）とテストbuildは警告0・エラー0。CoreはB00と同一hash。詳細は [B04-3-Result.json](refactoring/B04-3-Result.json)、ログは `artifacts/refactoring/B04-3-20260926/{before,after}`。実アプリ操作・配置は未実施。開発時のソース案内も新しい責務へ追従した。

次は **B04-4 — 実行時判定とcallbackの未検査経路を確認し、維持する責務を記録**。

## B04-4 — 実行時判定と停止中callbackの接続確認（2026-09-26）

状態: 自動検証・責務レビュー完了。開始点はB04-3 `3dc6512`。製品コードは変更せず、B04の入力整理を完了した。終了時の既存問題はB19に残す。

CoreInputRuntimeChecksを追加し、InputNative **598項目成功**（追加40）。Reasonのnull/捕捉/機能無効/文字入力/scope/Normal/Cameraの優先順位、+Utils追跡復元、internal axisの全consumer集約、Timeline例外、停止済みhandlerのWrapExisting反復・owner解除・performed/canceled各1回・Clear後再登録を確認した。最後の経路はホスト本体を抑止せず実行し、callback、キュー、patch、設定、カメラ参照を復元する。

テストbuildは警告0・エラー0。製品は変更していないためB04-3の新旧Release成功結果が適用でき、不要な再ビルドは行わなかった。CoreはB00と同一hash。詳細は [B04-4-Result.json](refactoring/B04-4-Result.json)、ログは `artifacts/refactoring/B04-4-20260926/verification`。実アプリ操作・配置は未実施。

### B04で維持した責務

- CoreInputPolicy.Reasonは短絡評価の順が仕様。状態snapshotを先に作ると、不要なOptions/Current読込や条件評価が発生するため、そのまま維持する。
- EffectiveRuleの通常操作・internal axis・Timeline・+Utilsは依存条件が異なる。共通の規則engineへ置換しない。
- CoreInputCallbackPatchは約60行で、delegate置換と二重wrap防止・canceled転送・Clear後の追跡解除が一体。もう一つのmanagerへ分割しない。
- CameraInputBindingsはInputActionの登録・binding構築・再構築・修飾キーの厳密一致を所有する。既存のNativeCallbacks/PluginBindings/Applyに加えB04の入力検査が成功しており、再bind順と所有は現状維持。各カメラ自身の破棄・切替はB10以降で確認する。
- UIのキュー状態とfocus状態は現時点で同じ寿命。要求登録・送信・演算を分けた範囲に留め、Shutdownの責務はB19で改めて扱う。

次は **B05-1 — Bookmarkのホスト反射APIへのアクセスを集約**。


## B05-1 — BookmarkのホストAPIへの接続を集約（2026-09-26）

状態: 実装・自動検証完了。開始点はB04-4 `231741e`。

BookmarkControllerの5か所の反射をBookmarkHostAccessへ移した。containerリスト取得、Grid更新、New、Delete、MultiNetListener購読判定が対象。GetTypeでの検索、BindingFlags、Invokeの配列・null引数、例外伝播、購読field未検出時のfalseを維持する。リストをcopy/cacheせず毎回ホストの同一Listを返す。BookmarkMoveActionはtypeof(BookmarkManager)で検索する別契約のため統合しない。未実装のImportコメントも変更しない。

BookmarkHostChecksを追加し、変更前後ともCommandCheckNative **31,247項目成功**（追加27）。リスト差替、raw/empty/null名、Grid(null)、削除確認対象の固定・Cancel・対象除去・非nullの別map、実MultiNetListener型のdelegate target有無を確認した。この検査は実ホストメソッドへのreceiver/引数をprefixで観測し、本体を抑止するため、Undo履歴やネット接続の動作を証明するものではない。finallyで元List/map/data/options/eventとpatchを復元する。通常Moveの実Undo/Redoは次ブロックで検査する。

新旧Release（旧形式はLangVersion=latest）とテストbuildは警告0・エラー0。反映後の静的レビューも指摘なし、CoreはB00と同一hash。詳細は [B05-1-Result.json](refactoring/B05-1-Result.json)、ログは `artifacts/refactoring/B05-1-20260926/{before,after}`。実アプリ操作・配置は未実施。

次は **B05-2 — public Moveから実ホストUndo/Redoまでの検査**。


## B05-2 — public Moveから実Undo/Redoまでを検査（2026-09-26）

状態: 自動検証・責務レビュー完了。開始点はB05-1 `4a93654`。製品コードは現状維持。

BookmarkMoveHistoryChecksを追加し、BookmarkNative **51項目成功**（追加22）。public MoveBookmark→実BeatmapActionContainer.AddAction→instance Undo/Redoを抑止なしで通した。同時刻no-op、履歴1件、BPM換算、名前/色/Data/list参照、Undo済み分岐の破棄、元順序と後から追加した同時刻Bookmark、非nullの別map/nullmap、mapから削除したData、消えたcontainer、差し替わったmanager listを確認した。

map guardで編集を止めた場合も、ホストはaction.ActiveとUndo/Redo通知を進める。そのためBookmark更新通知と履歴通知を別々に検査する。fixtureは元イベントと履歴instanceを退避し、元テストのupdates変数を増やさず、map/list/data/位置/tooltip/cache/staticとowned objectをfinally復元する。

BookmarkMoveActionは、対象保護→beat/BPM→安定順→同じcontainer list更新→UI/cache/eventという短い一連の処理。独立クラスとして既に責務がまとまっているため追加の分割はしない。ControllerのGetTypeによる検索と異なるtypeof(BookmarkManager)検索も保持した。Moveメニューも対象/譜面を固定し、previewとApplyの時刻を分ける現在の構造を維持する。既存BookmarkNativeが対象固定・Cancel・譜面変更・パネル閉鎖を検査するが、実機ホイール操作は未確認。

テストbuildは警告0・エラー0。製品はB05-1から不変で新旧Releaseの再ビルドは不要。CoreはB00と同一hash。詳細は [B05-2-Result.json](refactoring/B05-2-Result.json)、ログは `artifacts/refactoring/B05-2-20260926/verification`。実アプリ操作・配置は未実施。

次は **B05-3 — Bookmarkラベルの生成・再利用・削除・範囲と購読寿命の確認**。


## B05-3 — ラベルの更新・可視範囲・購読寿命（2026-09-26）

状態: 自動検証・責務レビュー完了。開始点はB05-2 `2984cc6`。製品コードは現状維持。B05の構造整理を完了し、実描画とシーン終了の確認は残件として扱う。

BookmarkLineChecksを追加し、BookmarkNative **73項目成功**（追加22）。実RefreshBookmarkLinesでTMP生成・同じラベルの再利用・再採番・変更反映・削除/再追加、可視範囲の両端と端外、moving beatと保存beatの独立、alphaと位置復元、EditorScale通知の登録/OnDestroy解除を確認した。inactive親のラベル状態を検査し、見た目やPlayModeのフレーム後Destroy完了は主張しない。activeで本物のOnDestroyを通すのは別rootのLinesControllerのみ。host manager/timeはinactiveを保ち、共有設定通知への副作用を避ける。

初回はfixtureがColor.yellowへFFFF00を期待して失敗した。参照UnityEngine.CoreModuleのget_yellow ILは(1, 0.92156863, 0.015686275, 1)、すなわちFFEB04。期待値を緩めず、試験用の色をnew Color(1,1,0,1)へ修正し成功した。製品のFormatLabelは変更していない。初回ログはverification、最終結果はverification-rgbに保存した。

テストbuildは警告0・エラー0。製品はB05-1から不変。CoreはB00と同一hash。詳細は [B05-3-Result.json](refactoring/B05-3-Result.json)、ログは `artifacts/refactoring/B05-3-20260926/verification-rgb`。実アプリ操作・配置は未実施。

### B05で維持した責務と残件

- LinesControllerは既に生成、ラベル文字列、可視範囲、位置、点滅にメソッドを分けている。追加managerを作らず、更新と購読の性質を検査した。
- RenderingOrderControllerは58行で作成と切替がまとまるため維持。隔離UnityにはURP DLLはあるがrenderer/pipeline assetとBackground sorting layerがない。host cameraStack取得はnull rendererを参照するため、初回overlay生成の実行証拠は未取得。実ChroMapperでShow on Top/FOV/前後関係を確認し、canvas単独破棄・scene終了時のstack所有はB19で扱う。
- SetGridBookmarkNameColorのpostfixは2設定条件でhost文字列を隠すだけ。単純な処理を分割せずソース確認に留める。
- BookmarkShortcutsは4つのInputActionの登録/guard/解放を所有し、ボタンと同じExecuteShortcutへ進む。InputNativeのdispatch/文字入力/capture検査を維持。IME、pause/loading、実ダイアログ併用の実機確認はB06後。
- Controllerの選択優先順位はCommandEditor→Move→現在時刻の短絡評価を維持。Start/OnDestroy購読順はB19まで変更しない。CSV Exportの形式と例外時ログ、Importの既存未実装部分（解析後の適用コードはコメントアウト）は構造整理で機能変更しない。
- BookmarkMenuUIのMoveとQuickCommandは確認済み。Spline編集の終了と所有はB11、CommandEditorはB06で扱う。

次は **B06-1 — Before/After範囲の表示部品をeditorの状態判断から分離**。


## B06-1 — Before/After範囲の表示部品を分離（2026-09-26）

状態: 実装・自動検証完了。開始点はB05-3 `a5c1edc`。

BookmarkRangeControlsViewが2つのラベルと6個の操作部品を所有し、生成とSetCounts/SetInteractableを担当する。editorはbefore/after count、active/conflict、再入防止、clamp、result.Range、preview更新判断を維持する。Viewは状態モデルやsessionを持たない。privateの互換aliasをeditorに残さず、単一の部品所有にした。

既存PreviewRangeUiChecksの6部品の取得をprivate fieldからRoot直下の実UI名へ変え、まず製品変更前に実行。その後view分離を適用して同じ期待値で再実行し、前後ともCommandCheckNative **31,247項目成功**。検査数は増やしていない。生成順、階層・名称・配置、相互focus、通知なし文字更新→ready/max評価→操作可否更新の順を保持する。クリック時にはeditorの最新countを読む。

新旧Release（旧形式はLangVersion=latest）とテストbuildは警告0・エラー0。静的相互レビューも指摘なし。CoreはB00と同一hash。詳細は [B06-1-Result.json](refactoring/B06-1-Result.json)、ログは `artifacts/refactoring/B06-1-20260926/{before,after}`。実アプリ操作・配置は未実施。

次は **B06-2 — ミニプレビューのGPU資源生成と再生状態設定を分離**。


## B06-2 — ミニプレビューのGPU資源生成を分離（2026-09-26）

状態: 実装・自動検証完了。開始点はB06-1 `817483d`。

CommandMiniPreview.Loadのmaterial/image/camera/texture生成13行を同クラスのCreateRenderResourcesへ移した。入力検査、古い資源の解放、phase/FOV保持、clock設定は元位置。抽出を逆に戻すと改行以外は元ソースと一致することを静的レビューでも確認した。

MiniPreviewResourceChecksを追加し、変更前後ともCommandCheckNative **31,264項目成功**（追加17）。資源とimageの接続、clip/layer、旧native参照の解放、foreign materialを破棄しないこと、不正JSON/空movement/NaN/負時刻/同時刻/floatへ丸められて同一になる区間/nonfinite FOV/無効duration、復帰、部分material生成後のcaller Dispose、二重終了を確認。既存のphase/FOV/Restart/描画/範囲再生成の検査も引き続き成功した。

初回fixtureはRenderTexture.depthを24に固定して失敗した。製品の24bit要求に対し、この環境でUnityが返す実際のdepthは32、その他の資源条件は正常だった。実測ログを残し、fixtureは有効な24/32bitを検査する。製品の要求値は変えていない。初回before/before-observeログを残し、最終の前検査をbefore-depthとした。

Load失敗そのものを完全なtransactionとは扱わない。image欠損でmaterial確保後に失敗する現行状態を再現し、そのmaterialは呼出側のcatchからDisposeして解放する現在の契約を固定した。

新旧Release（旧形式はLangVersion=latest）とテストbuildは警告0・エラー0。CoreはB00と同一hash。詳細は [B06-2-Result.json](refactoring/B06-2-Result.json)、最終ログは `artifacts/refactoring/B06-2-20260926/{before-depth,after}`。実アプリ操作・配置は未実施。

次は **B06-3 — 検査sessionの独立ファイル化と非同期終了の検査**。


## B06-3 — コマンド検査sessionを独立ファイルへ移動（2026-09-26）

状態: 実装・自動検証完了。開始点はB06-2 `140a2af`。

CommandCheckSessionを同じnamespace/型名のCommandCheckSession.csへ移した。本文・field・method・通知・破棄順はそのまま。draft/range/resultと生成検証はScriptMapperCommandCheck.csに残し、検査jobの寿命を探しやすくした。保存を伴うScriptMapperControllerとは寿命が異なるため統合しない。旧csprojとCommandCheckNativeの製品ソースリンクを同時に追従した。

CommandCheckSessionChecksを追加し、変更前後ともCommandCheckNative **31,293項目成功**（追加29）。現在/古いworkerのfault/cancel、失敗後の復帰、生成中Dispose後のsuccess/fault/cancel、再破棄・再入力、依存stamp変更後の次frame再検査、ReadPaths維持、Result保持、capture/Changedの呼出threadと生成workerの分離を確認した。完了gateを使い、Task.Runの外側taskの完了を待ってからTickする。固定sleepに期待を依存させない。試験ファイルは既存の一時Scratch配下のみ。

このfixtureは製品sessionソースを直接Compileする既存方式。製品DLLの組込みは両Releaseビルドと旧Compile登録で確認しており、実ChroMapperの非同期操作とは証拠を分ける。

新旧Release（旧形式はLangVersion=latest）とテストbuildは警告0・エラー0。CoreはB00と同一hash。詳細は [B06-3-Result.json](refactoring/B06-3-Result.json)、ログは `artifacts/refactoring/B06-3-20260926/{before,after}`。実アプリ操作・配置は未実施。

次は **B06-4 — Easingの境界を検査し、B06後の全5系統を確認**。

## B06-4 / Easingの境界検査とB06の節目確認

- EasingPicker（選択・Power・配置）、Drift partial（Drift操作）、EasingCurveGraphic（97点の生成・mesh・hover）、TransitionInput（token/spanとCore変換）は現状の責務を保持。小さなhelperの追加や共通scheduler化は不要と判断した。
- 製品変更なし。専用pickerとcurveでPowerの巨大値/小数/culture、狭いcanvasの左右配置・復帰、非有限curve・例外・hover、借用したUI一時状態の復元を16項目追加した。前のfixtureは継承されたOnPopulateMeshのoverloadを名前だけで引いたため失敗。VertexHelperのsignatureを明示し再実行した。失敗ログも保存。
- B06節目: CommandCheckNative 31,309、InputNative 598、BookmarkNative 73、ScriptMapperInputs 80、ScriptMapperRuntime 60成功。5テストprojectのbuildは警告0・エラー0。製品はB06-3から変更なく、両Releaseビルド結果を継承する。
- ログ: `artifacts/refactoring/B06-4-20260926/verification-overload`、`milestone`。Command/Input/Bookmark/Inputsは隔離Unity、Runtimeは.NET Framework stub検査。描画精度、DPI、実IME/他プラグインとの共存、URP overlayは実ChroMapper確認待ち。
- B06-2のRenderTextureはdepth=24を要求し実getter=32を観測。host managed ILでも3int ctorからnative format選択/getterへ委譲することを確認したが、native側の選択条件は断定しない。これは自動検査環境の観測であり実機描画の証明ではない。
- B04で再現した同フレームend/select時のshutdown解除漏れはB19で独立修正する。自動検証の成功と実機確認待ちを区別し、独立したB07の入力データ境界へ進む。配置・実アプリ操作・pushは行っていない。

## B07-1 / スナップショット用の依存ファイル読み込み

- Freeze内の辞書初期化・disk読取前後stamp確認・script directory収集をprivate ReadDependencyFilesへそのまま抽出。収集するpath決定、live JSONによる上書き、ReadPaths、fingerprint、snapshot作成はFreezeに残した。
- 元製品で29項目を追加して109項目成功後に抽出し、変更後も同じ出力で109項目成功。全v2/v3/v4の既存検査に加え、独立scratchのCSV/script/bookmark/audioの収集、live 4ファイル優先、大小文字、size/UTC ticks、directory末尾separator、previousReadsの参照保持、実Core生成後のRecordReads縮小、未読JSONのlock例外と復旧、過去snapshot不変を保護した。
- 旧Release（LangVersion=latest）、SDK Release、ScriptMapperInputs buildは警告0・エラー0。検査は隔離Unity EditMode、ログは `artifacts/refactoring/B07-1-20260926/before` と `after`。外部Coreソース/ファイル形式/mtime方式/ホスト実データは変更しない。
- 次はfrozen/current stampの組立を共通化し、コピーと投影の境界を確認する。実ChroMapper操作・配置・pushは未実施。

## B07-2 / 依存stampの共通組み立て

- frozen辞書から取得するstampと現在diskから取得するstampの共通部分をBuildDependencyStamp(Func<string,string>)へ抽出。IsLive除外、大小文字を無視したpath整列、path:stampと改行の書式、missing値はそのまま。現在値の取得とfrozen値の取得は別に維持する。
- 変更前は直前B07-1 afterの109項目を基準にし、変更後も109項目・全console一致。関連外の変更がないため重複する変更前実行は行わない。旧Release（LangVersion=latest）、SDK Release、ScriptMapperInputs buildはいずれも警告0・エラー0。
- ログ: `artifacts/refactoring/B07-2-20260926/after`。単なる重複抽出のため新しい実装追従testを増やさず、B07-1の外部変更/live除外/順序/欠損/RecordReadsによる縮小を使った。次はグラフコピーの専用境界を分離する。

## B07-3 / 譜面コピーの独立境界と入力領域の確認

- IdentityComparer・CopyForSerialization・CheckJsonTreeの本文をScriptMapperSerializationCopyへ移動。型判定順、shell作成後queue投入、callerのseen、辞書key共有、配列順、opaque共有、MemberwiseCloneの取得時機、JSON深さ64・path・診断文言は維持。旧private入口/signatureは委譲facadeとして残す。機械比較でも移動本文はmethod名/access以外一致した。
- 旧csprojとInputs/CommandCheckの実ソースCompileを同じ差分で追従。SDKのglobも両Releaseビルドで確認し、開発案内にコピー/投影の入口を追加した。
- 変更前後でInputs127、CommandCheck31,309項目成功、console一致。追加18項目はJSON64/65・循環・host JSON.Cloneの子共有規則、BaseItem/list/dict/arrayの混合共有・元データ不変、bookmarksの同beat順・missing/null/empty、_notes優先、v4filenameの大小文字と順序、canonical化を保護する。
- Coreの既存SnapshotRegression（前処理・凍結所有・末尾note・非保存・取消）とRegression（285,447 assert・162 Python golden fixtures）も成功。今回は既存goldenを照合し、Python実行の全比較corpusを再生成したものではない。Coreソースの未コミット変更なし・使用DLL hash維持を確認。
- ScriptMapperInputProjectionは72行の純粋変換として現状維持。Capture/ReadEditorSignatureのhost serializer選択と軽量通知判定も仕様を保持。ScriptMapperInputChangedPatchのRefresh/BPM/Settings3経路は小さく、既存Inputsの実setter通知・同値無視・patch接続検査を維持する。シーン登録解除はB19で扱う。
- ログ: `artifacts/refactoring/B07-3-20260926/before`、`after`、`core`。旧Release（LangVersion=latest）・SDK Release・両test buildは警告0・エラー0。B07自動検証を完了しB08生成・保存の責務へ進む。実ChroMapper操作・配置・pushは未実施。

## B08-1 / 保存結果の同期確定

- Tick内のCreateFile→ClearError→SaveLog→必要時Apply→Status→warning→fingerprint→FinishedをCommitSavedJobへ抽出。revision/context・editor signature・dependency stampのgate、ReadCandidate、Write Failedのphase設定は元の位置に保持。gateと書込みの間にawait/yieldを追加しない。
- 元製品で24項目を追加した84 Runtime scenarioが成功し、抽出後も同じ84項目成功。SavedMap不一致・candidate拒否・完了直前のeditor/dependency不一致でsentinel出力/log不変、Save/検証/保存/Apply/Finished順、Shutdown再入時の単一worker、古いfault非反映、previewで一切書込みなしを確認。
- testはcontrolled stubによるhost Save/candidate/Apply観測と実Coreのscratch出力。stub初期値same/true/nullは従来動作を維持。Coreの原子的保存はfile単位であり複数directory全体のtransactionとは扱わない。旧Release（LangVersion=latest）・SDK Release・Runtime buildは警告0・エラー0。
- ログ: `artifacts/refactoring/B08-1-20260926/before`、`after`。次はStartJobのスナップショット生成本体を分離する。
- B07-3コミット78be209の手動確認用結合DLLも配置無効で生成済み: `artifacts/refactoring/B07-3-20260926/review-package/package/Plugins/ChroMapper-CameraMovement.dll`、SHA256 `263115F921652F454C1FE10CF579A0C3B0012A777D54A6546AE6363CE6BA2FED`。配置の扱いをユーザーへ確認中。現ホストDLLは開始時のhashのままで、まだ変更していない。

## B08-2 / job専用の非同期生成本体

- StartJobのTask.Run、requestのrevision/context/readPaths capture、Freeze、同じfingerprint時のreturnを維持。以後のmapper/logger/timer生成、MapSnapshotAsync、例外診断付与、取消確認、RecordReads、fingerprint/JSON/result作成をstatic GenerateSnapshotJobAsyncへそのまま抽出した。helperはjob.Inputを使い共有controller状態に触れない。
- 直前B08-1 afterを基準に変更後84 Runtime scenario成功・console一致。Inputsも直前B07-3 afterの127項目と一致し、実入力/実patch接続を維持。旧Release（LangVersion=latest）・SDK Release・両test buildは警告0・エラー0。
- ログ: `artifacts/refactoring/B08-2-20260926/after`、`integration`。変更していないCore回帰はB07-3の成功と同一DLL hashを継承。例外stackには新helper名が入るが診断のmap/command/read/logと公開表示条件は保持する。保存jobとCommandCheckSessionは寿命と副作用が異なるためschedulerを共通化しない。

## B08-3 / Python子process・log・watcherの境界

- 製品変更なし。RunPythonはprocessの開始・待機・fresh output判定・反映・finally解放という同じ寿命のまとまりとして維持。Logger28行、FileWatcher46行、通常版DiagnosticTraceのno-op facadeもこれ以上分割せず現状維持とした。
- 既存console自exeの子起動6assertを専用WinExe fixture29項目に置換し、Logger/Watcher18項目を追加。Runtime合計は84-6+29+18=125項目成功。helperはRuntimeの非参照ProjectReferenceでbuildし、得られた出力pathからexeのみRuntime出力へcopy。PEのGUI subsystemもfixtureで確認する。
- processは成功/非zero・freshness・missing/不正JSON・45秒ちょうどと超過・入力変更/Shutdown/iteratorDispose、旧camera維持とFinished・log・gate・wrapper解放・実子終了を検査。固有scratch markerを持つ専用子のみ使用し、実Python/実ChroMapper/ユーザー譜面を操作しない。
- 最初のfixtureはGetProcessByIdだけで終了コードを読んで失敗した。ローカル.NET Framework ILでExitCodeがhaveProcessHandleを必要とすることを確認し、ready gate中の生きた子のHandleを取得・Disposeまで保持して再実行成功。失敗ログは `verification`、成功ログは `verification-handle` に保全。
- Loggerは通常log末尾2000、warnings先頭2000、件数/最後のwarning/error・最初の既知診断位置を検査。Watcherは専有FSWのOS通知を止め、登録済callbackをprotected通知入口から呼びrename旧新path・overflow・大小文字・親directory/prefix・queue全消費・Dispose後queue・構築時missingを固定。実OS通知の統合検査はB08-2 Inputs127項目を継承する。
- Runtime/child build警告0・エラー0。製品はB08-2の両Release buildから未変更。Core Regression/SnapshotRegressionは同一Coreを確認したB07-3の結果を継承。B08自動検証完了、B09再生計算へ進む。実機確認・配置は未実施。

## B09-1 / CameraPlus poseのJSON変換

- CameraData.LoadFromJsonのposition/rotation/head offset/FOV読取りをReadMovementPoseへ移動。duration/decimal累積誤差・visible/turn/ease flags・Movements追加はcallerに残し、途中例外時の先行entry/統計保持も維持した。新public API・DTO変更なし。
- 相対比較だけでは同じ計算の同時変化を捕捉できないため、手書きJSONとliteral値で30項目を追加。offset→scale→match、350→10最短角、linear/cubic四分点、Duration/Delay/等号loop、飛ばし時のpreview/normal FOV差、巻戻し・非有限値・visible layer・JSON省略値/再読込/途中失敗/cultureを元製品で固定した。
- 前後CommandCheckNative31,339項目・console一致、両Release（旧経路LangVersion=latest）とtest buildは警告0・エラー0。専有disabled Cameraだけを使いOptions/Culture/SettingsFOVを復元。ログは `artifacts/refactoring/B09-1-20260926/before` と `after`。
- 再現した既存問題: fr-FRでdotted EndPosをnormalizationより前にraw parseしFormatException。TurnToHead fullは計算後Euler回転で上書きされ、horizontalは両transform代入を通らず前位置/回転を保持する。OBSERVEと現行値assertで確認した。構造抽出には修正を混ぜず、B09-3（小数解析）・B09-4（追従分岐）で個別修正と回帰を行う。

## B09-2 / 再生時刻から区間と補間率への計算

- dataLoaded早期return以後の時刻補正・preview有限値検査・区間送りとFOV引継ぎ・進行不能guard・movePerc計算をUpdateMovementProgressへ同本文で抽出。変換後のcurrentSecondsはそれ以降に参照がなく、call位置とCameraUpdateのpublic/virtual入口は変更しない。
- 直前B09-1 afterから変更後31,339項目・console一致、旧Release（LangVersion=latest）・SDK Release・test build警告0・エラー0。literal期待値に加え既存Range/PreviewContinuityの長い区間・BPM範囲を含めて確認。ログ: `artifacts/refactoring/B09-2-20260926/after`。
- JSON解析と頭追従の既存問題は引き続きOBSERVEで再現。次の2コミットでは機械的移動と区別し、原因と変更後の期待値を明示して個別修正する。

## B09-3 / EndPos・EndRotの小数解析不具合修正

- B09-1/2の元製品でfr-FRの正常なdot小数がFormatExceptionになることを再現済み。ReadMovementPoseのEndPos/EndRotには正規化した解析の直前にraw解析が重複しており、その2行だけを削除した。Start側と同じ既存の小数点変換後に一度解析する。
- 意図的な挙動修正として構造抽出とは別コミット。旧問題1assertをja-JP/en-US/de-DE/fr-FR×dot/commaの8項目へ置換。start/end position/rotationが同じ値となり、既存の不正値例外・途中entry保持・欠損vector処理も成功。総数31,346（純増7）。
- 旧Release（LangVersion=latest）、SDK Release、CommandCheckNative build警告0・エラー0。隔離Unity検査成功、ログ `artifacts/refactoring/B09-3-20260926/after`。実アプリの言語切替/UI操作は未確認。
- ユーザーから「今は配置せず作業を続行」と回答済み。今後も本作業中はDLLを配置せず、検証・ローカルコミットを続ける。B08-1に記録した配置確認はこの回答で解決した。

## 2026-09-26 / ユーザー指示による中断と再開準備

- 利用枠リセット準備のため作業を中断。最終実装はB09-3の9bd4f91227ba4fcab40c6e8c8a255144c50f4349。31,346 CommandCheck検査と両Release build成功後のcommitで止めた。B09-4の頭方向追従修正は未着手。
- 並行agentをすべて停止し、未完了fixtureを完成済み/実行済みとして扱わない。停止確認時に検証Unity・専用Python子processの残留なし。製品/テストの未コミット変更なし。
- 再開情報は [RefactoringResume.md](RefactoringResume.md)。元stageの全ファイルを artifacts/refactoring/resume-20260926-9bd4f91/staging にコピーし、各SHA256照合とmanifest.csvを作成。元stageも維持。Gitには文書のみを追加し、未実行draftを製品/test projectに導入しない。
- ユーザーの「今は配置せず作業を続行」を継承。配置・push・実機操作は未実施。再開指示が来るまでは追加作業を行わない。

## B09-4 / 頭方向追従の代入条件修正（2026-09-27）

- ユーザーの再開指示に従い36e86e6から単独で再開。サブエージェント・DLL配置・実ChroMapper操作は使用しない。
- full追従を補間Eulerで上書きし、horizontal追従では位置を適用しない既存条件を1行修正。新しい回帰が修正前製品で失敗することをbefore-fixに保存した。
- 通常/独立preview × movement ON/OFF × full/horizontalを16項目で検証。座標演算順、horizontalのpitch/roll、主カメラ/global FOVの所有境界を確認。旧観測2項目を置換して合計31,360項目成功。B09-3の小数点回帰は保持。
- 旧Release（LangVersion=latest）・SDK Release・test buildは警告0/エラー0。ログはartifacts/refactoring/B09-4-20260927/after。Coreと配置済みDLLのhashは中断時と一致。実機確認は未実施。
- MovementScriptJsonは公開DTO契約、TransitionInputは既存の編集span/全体検証境界を守るため現状維持。B09の自動検証を完了し、次はB10のモードごとの整理。

## B10-1 / Defaultカメラの一時入力初期化

- Deactivate/Shutdownのflag・入力値初期化だけResetTransientInputへ移動。wasActive取得→初期化→Disable→必要時のcursor解除の順は保持。
- 保全済み検査ドラフトのPlugin型の名前解決とC#14のfield識別子を直し、元製品で32項目を先に実行。未ビルドdraftの修正であり製品不具合ではない。
- InputNativeは前後630項目・console完全一致。両Release/testは警告0・エラー0。ログ: artifacts/refactoring/B10-1-20260927/{before-repaired,after}。
- plugin有効・entry押下中のShutdownではcanceledから他モードentryが再有効化されることを3モードで観測した。抽出には混ぜずB19の統括終了で検討。OS cursorはprefixで遮断し、実UIやマウス操作は未検証。

## B10-2 / Plusカメラの一時入力初期化

- Deactivate/Shutdownが共通で行うflag・mouse値の初期化だけResetTransientInputへ抽出。camera対象・FOV・解除順・他モード復帰条件は変更しない。
- B10-1 afterとInputNative630項目/console完全一致、両Release/testは警告0・エラー0。artifacts/refactoring/B10-2-20260927/after。実機確認・配置なし。

## B10-3 / Orbitカメラの一時入力初期化

- Deactivate/Shutdownの一時状態7行のみResetTransientInputへ。marker表示解除・破棄、対象とoffset/距離/角度の保持、各action通知順は変更しない。
- B10-2 afterとInputNative630項目/console完全一致。両Release/testは警告0・エラー0。artifacts/refactoring/B10-3-20260927/after。次は起動座標計算の検証と分離。

## B10-4 / Orbit起動座標計算

- canOrbitCamera=true後・他mode停止前の距離/方位/仰角計算だけInitializeOrbitCoordinatesへ抽出。評価回数と演算順は保持。
- 所有InputActionの実performed/canceledで3モード×3画面、座標維持、marker、5つの象限/上下clamp、windowなし/targetなしを34項目追加。UI cursor要求はB10-1 fixtureのprefixで抑制し、OS入力操作はしていない。
- 元製品と抽出後のInputNative664項目/console一致。両Release/testは警告0・エラー0。artifacts/refactoring/B10-4-20260927/{before,after}。

## B10-5 / Camera Controlの値処理を画面生成から分離

- PasteのGUI clipboard取得順（position→rotation→clipboard）を保持し、以降の処理をApplyPastedCameraValuesへそのまま移動。Copyの書式と丸めをFormatCameraValuesへ。保存先や対象選択の優先順位は変更しない。
- 元製品でmain/sub/layout/両flagの4状態×4項目を追加して680項目成功。抽出後にq/tab/label、不正値fallback、en-US/fr-FRの2形式を8項目追加して688項目成功。OS clipboardは読み書きせず文字列境界だけを実行。
- 既存差異: Pasteはorigin offsetを自前でも加算してから、再びoffsetを加えるcontrollerへ渡す。Copyは現在culture、PasteはInvariantで小数点を解釈する。互換性維持の本ブロックでは両方を保持し、明示した固定値で記録した。実機で期待する操作への修正は別差分の対象。
- 両Release/testビルド警告0・エラー0。artifacts/refactoring/B10-5-20260927/{before,after}。B10自動検証完了。入力/マウス/表示の実機確認は未実施。次はB11 Spline。

## B11-1 / Splineブロックの出力構築

- 1blockのStringBuilder処理をAppendBlockCommandへそのまま移動。block間space、引数順、q丸め、cnct/syncを保持。
- 保存draftの出力22項目と資源観測2項目を実行し、元製品と変更後で712項目/console一致。両Release/testは警告0・エラー0。artifacts/refactoring/B11-1-20260927/{before,after}。
- 正常cleanupで4つのGameObjectに対応する4 Materialが即時観測で残り、invalid rzはblock登録前に生成した1 handleがCleanup対象外。同期観測だけでframe後の解放を主張せず、B11の資源fixで遅延検査を加える。
- BSPLINE.cnctがspline扱い、de-DE targetの1.5が15となる既存解釈差異を観測。出力抽出とは分離して記録。

## B11-2 / Spline描画点列

- PathLineRendererへの代入は呼出元に残し、点列計算だけBuildPathLinePointsへ。前後blockのcnctガイドと1区間21点、共有端点の重複を維持。
- B11-1 afterとInputNative712項目/console完全一致。両Release/test警告0・エラー0。artifacts/refactoring/B11-2-20260927/after。次は資源所有/遅延解放の修正。

## B11-3 / Spline資源の所有とフレーム後解放

- 生成GameObjectとインスタンスMaterialを作成直後に登録。正常block以外に、rz解析失敗など登録前の資源もCleanupで解放する。共有shader/外部Materialは所有対象にしない。
- 修正前の実PlayMode frame後にMaterialが残る回帰失敗をresources-beforeへ保存。修正後は正常/解析失敗×3反復でGameObject/Material消失・二重Cleanupを30項目確認（resources-after）。同期観測だけで完了とする境界を改善した。
- UnityRunner.cs.txtへ任意のIEnumerator検査入口を追加。-cameraDeferredType SplineDeferredChecksで実frameを進め、60秒timeoutと例外を失敗にする。通常のEntryPoint実行も保持し、InputNative712項目/consoleはB11-2と完全一致。
- 両Release/test警告0・エラー0。artifacts/refactoring/B11-3-20260927/{resources-before,resources-after,after}。DLL配置・実アプリ操作なし。次はSpline編集開始/終了・失敗の入力状態。

## B11-4 / Spline開始失敗時の入力状態

- lifecycle-beforeで空コマンド再開始後にdrag/mouse actionが有効なまま残る失敗を再現。StartEditing冒頭をShutdownEditingStateにし、解析/線更新/有効化の失敗時も同じ終了処理を通して元例外を再throw。
- 実Awake→開始→空再開始→再開始→解析失敗→再開始→Complete/Cancel→実OnDestroyを2経路・20項目で確認。frame後の資源消失、キー登録数の復帰、main camera pose/FOV不変も検査。OS cursorや実ChroMapperには操作なし。
- 712通常検査はB11-3とconsole完全一致。両Release/test警告0・エラー0。artifacts/refactoring/B11-4-20260927/{lifecycle-before,lifecycle-after,after}。Bookmark画面の選択/表示との実機連携は未確認。

## B11-5 / Spline制御点1個の解析と生成

- q入力1点をAddCameraPointへ抽出。座標→handle生成→rz/fov解析の順序と既存の解析規則を保持。ターゲット解析は既存ParseTargetParams、点列と出力はB11-1/2の境界を使用。
- 通常InputNative712項目/consoleはB11-4と一致。資源のframe検査30・実開始終了20も成功。両Release/test警告0・エラー0。artifacts/refactoring/B11-5-20260927/{after,resources,lifecycle}。
- BookmarkMenuの開始catchの破棄、Complete/Cancelのfinally表示復帰、選択/Close時のForceStop接続をソース確認し現状維持。実アプリのマウスドラッグ・選択変更・表示連携はユーザー確認待ち。B11自動検証完了、次はB12。


## B12-1: プレビュー保存状態の命名（2026-09-27）

- 公開 `previewEve` の9要素を名前付きtupleに変更。フィールド名・要素順・CLR型・保存/復元の処理順は維持した。
- 変更前に6フラグ4組、主カメラpose/FOV、繰返しExit、外部からのtuple代入、公開CLR型を14項目で固定。変更後もCommandCheckNative 31,374項目のconsole全体が一致。
- 両Release・関連テストは警告0/エラー0、Core hash維持。記録: [B12-1-Result.json](refactoring/B12-1-Result.json)。
- `reload=false` の保存/復元を隔離Unityで確認。完全なStart/Reload、本体UIModeと実画面は未確認。DLL配置・サブエージェントなし。
- 次はUpdateの巻戻し/更新順を固定して、一責務ずつ整理する。


## B12-2: 再生更新の呼出境界（2026-09-27）

- Update内の再生更新条件と本体を`UpdatePlaybackAtCurrentTime`へ同文抽出。時刻getterの評価位置・回数、巻戻し時のcamera→recorder→blendshape、Bookmark→camera→recorder→blendshape→counter→OSCの順を保持。
- 無効/同時刻/前進/巻戻し/強制reload/Recorder読込中/Recorder無効の7ケース×3項目を変更前で固定し、変更後もInputNative 733項目のconsole全体が一致。
- 境界spyで呼出順・beforeSeconds・reload状態を検査。個々の再生計算は既存検査、VRM実モデルと本体シーン操作は未検証。VRM条件部は同文移動。
- 両Releaseとテストbuildは警告0/エラー0。検査初版はHarmony旧解除APIのcompile errorがあり、現DLLのUnpatchSelfへ修正後に前後検査を実施。製品差分は抽出のみ。
- [B12-2-Result.json](refactoring/B12-2-Result.json)。DLL配置・サブエージェントなし。


## B12-3: Startの入力接続準備（2026-09-27）

- StartのInputAction作成からBookmarkShortcuts初期化までを`InitializePluginInputActions`へ同文抽出。0.5秒yield、Bookmark初期化とイベント購読の位置はそのまま。
- 差分で元の全入力文の同一性を確認。InputNative 733項目のconsoleはB12-2後と一致、両Release警告0/エラー0。低影響の抽出なので同文をなぞる追加テストは設けない。
- 完全な本体Startは隔離UnityのUI検査では代替できない。初期化途中・二重終了はB19で扱う。実機起動/配置なし。
- [B12-3-Result.json](refactoring/B12-3-Result.json)。


## B12-4: Reloadのモデル読込要求（2026-09-27）

- Reload内の4つのStartCoroutineを`RequestModelLoads`へ同文抽出。ScriptMapper通知と入力状態確認の後、表示設定より前という順序も変更していない。
- 不要な要求DTO/共通schedulerは設けず、既存コルーチンを入口として残す。非同期反映・失敗/終了時のガードはB13/B19で個別に扱う。
- InputNative 733項目のconsoleはB12-3後と一致、両Release警告0/エラー0。[B12-4-Result.json](refactoring/B12-4-Result.json)。
- 実モデル読込・本体の全Reloadは未検証。次にB12節目の全5系統を実行する。配置なし。


## B12-5: 全5系統の節目検査（2026-09-27）

- B12-4製品に対してCommandCheckNative 31,374、InputNative 733、BookmarkNative 73、ScriptMapperInputs 127、ScriptMapperRuntime 125が成功。
- deferred Spline資源30項目、開始/終了20項目も成功。全テストbuild警告0/エラー0、Core hash維持。実行は隔離Unityとstub .NET48で、本体の操作ではない。
- B12第一段階を終了。公開static/APIを残し、preview保存・入力接続準備・モデル要求・再生更新の境界を用意した。Start/Reloadのscene構築を一括移動せず、残る所有関係はB19で整理する。
- B04/B10で再現済みの終了後blocker残留、入力canceledによるpeer再有効化はB19へ継続。実モデル・完全なStart/Reload・再入場は未確認。これらの成功を前提にした変更はしていない。
- [B12-5-Result.json](refactoring/B12-5-Result.json)。DLL配置・実機操作・サブエージェントなし。次はB13。


## B13-1: モデルpose保存・復元（2026-09-27）

- UnityUtilityへCaptureTransforms/RestoreTransformsを追加し、通常Avatar・Saber・VRMの重複を置換。公開List/tuple型は維持。先頭root＋GetComponentsInChildrenのroot重複、非active子の除外、world position/rotationとlocalScaleの復元順も維持。
- 通常Avatar再利用と実RuntimeGltfInstanceに16項目を追加。固定offset/scale、保存子の復元、表示/非表示、モデルなしを変更前に検証し、変更後のCommandCheckNative 31,390項目consoleが一致。InputNative 733もB12節目と一致。
- 通常AvatarはY/ZをoriginMatchOffsetで上書き、VRMは加算する既存差を固定した。今回の共通化で修正していない。root重複も互換性のため残す。
- 最終両Release/テストbuild警告0/エラー0（検査初版のobject比較warningはGameObject castで解消）。実モデルファイル読込、animation/mesh表示は未検証。ロード境界は次ブロック。
- [B13-1-Result.json](refactoring/B13-1-Result.json)。DLL配置・サブエージェントなし。


## B13-2: VRM読込と反映の境界（2026-09-27）

- 公開LoadModelAsyncは維持し、internal reader overload、実VrmUtility呼出、ApplyLoadedModelに責務を分離。外部DLL版・material generatorの種類・反映順は変更していない。
- 実RuntimeGltfInstanceとTaskCompletionSourceによるdeferred検査10項目。読込中の二重要求、成功時の割当/順序/layer、reader例外、旧modelのDestroy、失敗後再試行を確認。mesh/option更新はspyで、ファイルdecoderや実表示の検査ではない。
- 追加の例外試験でAvatarOptionLoadが失敗するとTaskはfaultedなのにloadActiveがtrueのままになる既存問題を再現。OBSERVEとして固定し、次ブロックで正常期待へ変更する。
- CommandCheckNative 31,390項目はB13-1後とconsole一致。両Releaseと検査build警告0/エラー0。[B13-2-Result.json](refactoring/B13-2-Result.json)。配置なし。


## B13-3: VRM反映失敗時の復帰（2026-09-27）

- B13-2で再現したbusy残留を修正。ApplyLoadedModelをtry/catch/finallyで囲み、例外時は部分modelをDestroyしてavatarをnullへ戻す。例外自体は従来どおりTaskへ伝播し、finallyでloadActiveを解除する。
- 正常期待に変更した検査は修正前に失敗（`before`）。修正後は専用12項目成功し、次frameでのmodel破棄と再試行成功まで確認した。
- CommandCheckNative 31,390項目consoleはB13-2後と一致。両Releaseと関連検査build警告0/エラー0。[B13-3-Result.json](refactoring/B13-3-Result.json)。
- 外部VRM reader/mesh/option適用は制御された境界。実ファイルのdecodeや実画面ではない。次はシーン終了と遅延完了の所有関係。配置なし。


## B13-4: VRM遅延結果の所有と取消（2026-09-27）

- 読込開始時にpathと要求tokenを保存。別pathへ変更された結果/取消済み要求のmodelはDestroyし、共有avatarへ反映しない。読込ownerだけが自分の要求を取消でき、古い成功/失敗/finallyが後続要求のbusy/modelを変更しない。
- ShutdownPluginRuntimeState/OnDestroyの先頭からVRMのCancelPendingLoadを呼ぶ。外部readerの実行自体は中断できず、到着した結果の破棄で安全性を確保する。
- 選択変更の正常期待は修正前に失敗。修正後は専用20項目成功（反映失敗後再試行を含む）。他owner取消、二重取消、旧結果が新要求読込中に完了、旧reader失敗が新model反映後に完了、次frameの破棄を検査。
- 31,390/733の既存検査console一致、両Release/関連検査警告0/エラー0。[B13-4-Result.json](refactoring/B13-4-Result.json)。
- 完全なscene teardown、通常assetbundle、実VRM decode/mesh表示はこの検査の範囲外。取消の全シーン所有関係はB19でも再確認する。配置なし。


## B13-5: 通常Avatar/Saberの読込後表示（2026-09-27）

- CustomAvatarLoad/CustomrSaberloadの最後の姿勢・表示処理をApplyCustomAvatarDisplay/ApplyCustomSaberDisplayへ同文抽出。公開コルーチン名とFile.Exists/busy条件は保持。
- asset readerをHarmonyで置換し、実GameObjectを返す18項目を変更前/後で実行。二重要求抑制、読込結果、snapshot、pose/visibility、同一path再利用、reader失敗・旧model破棄・再試行のconsoleが一致。
- 既存31,390項目もB13-4後と一致。両Release/検査build警告0/エラー0。[B13-5-Result.json](refactoring/B13-5-Result.json)。
- 実assetbundle decodeはこの検査には含まれない。通常Avatar callbackはOptionsの現在pathを参照し、Controllerコルーチンの世代/終了判定も未整備であるため、B19で共有所有関係とともに扱う。VRMの要求取消と同等に修正済みとは扱わない。配置なし。


## B13-6: Shader読込資源の所有（2026-09-27）

- AddVRMShadersのmanifest streamをusing、取得bundleをfinally/Unload(false)で解放する。Shader辞書とasset参照は残す。正常時だけでなく重複名登録の例外時にも解放する。
- 隔離Unityで実埋込vrmavatar.shadersをロード。変更前はbundle残留で失敗、変更後は9項目成功。Shader名/参照、生存、再初期化、Shader_FindPatchの辞書hit/未知名fallback、例外後bundle解放を確認。外部由来Shader資産を再生成・変更していない。
- 31,390項目もB13-5後と一致。両Release/テストbuild警告0/エラー0。[B13-6-Result.json](refactoring/B13-6-Result.json)。
- **検証環境の限界**: Unity生ログには`Unrecognized InputUpdateType: Editor`が出る。B13-6の変更前/後とB13-5のdeferred検査にも存在し、今回のShader変更起因ではない。resource assertionと各exit codeは成功だが、Editorログ全体が無エラーとは扱わない。B20でdeferred runnerと参照InputSystemの整合性を確認する。実VRM描画は未確認。配置なし。


## B13-7: VRM表示オプションとB13到達点（2026-09-27）

- `avatarAnimation && animation`という条件ではOFF時にenabledへ代入されないため、Animationとclipの存在だけを条件にし、ON/OFF双方を反映する。変更は条件式1か所。
- 実VRMLookAtHead/Blinker/Animation/VRMSpringBoneの有効フラグを8項目追加。Animation OFFは変更前に失敗、変更後CommandCheckNative 31,398項目が成功。VRM読込20項目も成功。両Release/関連テストbuild警告0/エラー0。[B13-7-Result.json](refactoring/B13-7-Result.json)。
- B13ではpose共通化、通常Avatar/Saber読込後表示、VRM reader/反映/要求所有、表示オプション、Shader資源を整理・検証した。全モデルの実表示はユーザー確認待ち。
- 継続事項はB19の通常asset callbackとControllerコルーチンの終了世代管理、B20のdeferred Editor入力ログ整合性。現時点で全ライフサイクルが解決済みとはしない。UnityUtilityの補間/階層対応はB14でも検査する。次はMovementRecorder。
- DLL配置・実ChroMapper操作・サブエージェントなし。


## B14-1: Recorder解析の同期境界（2026-09-27）

- ReadMetaDataAsync/ReadRecordDataAsync内の同期BinaryReader処理をprivate helperへ抽出。Task.Run、catch/log、公開DTO名（NUllObject/searchStirngs含む）、public入口、Options読取位置、frame/対応Transformの順を維持。
- 実binary fixtureとGameObjectで29項目。metadata、Avatar/Saberのindex対応、記録scale、offset、負時刻/0/1/1.5/2/末尾超過、角度、巻戻しreset、cache再読込のconsoleが変更前後一致。
- 初期nextSongTime=0から先頭T-poseを飛ばす既存仕様を固定。独立した不具合として単一model読込のNullReferenceException、壊れたmetadata後のbusy残留、空recordのready化を再現・OBSERVE記録。次の小ブロックで修正する。
- 31,398項目consoleはB13-7後と一致。両Release/関連テストbuild警告0/エラー0。[B14-1-Result.json](refactoring/B14-1-Result.json)。
- 実ChroMapper再生/配置なし。deferred Editor入力ログの既存互換問題はB13-6記録のとおりB20で扱う。


## B14-2: 単一modelのRecorder読込（2026-09-27）

- 初回完了と同一file/model再利用のscale代入にAvatar/Saberそれぞれnull確認を追加（4代入のみ）。存在しない相手側にアクセスしていた例外を修正。
- B14-1のOBSERVEを正常期待に変更して旧コードで失敗を確認。修正後35項目成功し、各単一modelの対応index、固定中間pose、再読込まで確認。両modelの既存値も同じ。
- 両Releaseと直接関連する検査build警告0/エラー0。[B14-2-Result.json](refactoring/B14-2-Result.json)。次は失敗/空recordのready/busy管理。
- 実binary＋隔離Unityの実Transform検査。実アプリ/配置なし。


## B14-3: Recorder読込の失敗状態（2026-09-27）

- SetMovementDataAsyncの読込部分をtry/finallyで囲み、metadata不正returnや対応付け例外でも_initActiveを解除する。公開readerのcatch/log/戻り値の方針はそのまま。
- recordCountが2未満、必須names/settings欠損では_initを立てない。record本文読取後は実frame数と宣言数の一致を確認してから再生可能にする。部分readの既存catchが握り潰す例外を正常完了扱いしない。
- 不正metadataで旧コードの回帰検査が失敗。修正後は41項目成功。空・1frame・途中切れの拒否、空データUpdateの無害性、metadata/正規表現失敗後再試行を確認。
- 両Release/直接関連検査build警告0/エラー0。[B14-3-Result.json](refactoring/B14-3-Result.json)。scene/model切替中の非同期所有はB19で別途扱う。配置なし。


## B14-4: Recorderモデル対応付け（2026-09-27）

- Avatar/Saberのループを識別名の正規化後に完全一致することを確認し、MapModelTransformsへ統合。typeだけを引数化し、regex作成順・子列挙順・最初に一致するindex・rescaleの上書き順を維持。
- scaleはrefで渡して元の公開fieldが更新される位置も維持。勝手なDictionary化や並べ替えは行わない。既存のログ文字列も同じ。
- 実binary/Transform検査41項目のconsoleがB14-3後と一致。両Release/関連検査build警告0/エラー0。[B14-4-Result.json](refactoring/B14-4-Result.json)。配置なし。


## B14-5: Recorder時刻進行（2026-09-27）

- MovementUpdateのframe選択と補間率計算をUpdateMovementProgressへ同文抽出。呼出は従来の初期化確認直後。Transform適用とoffset/scaleの演算順は移動していない。
- 先頭T-poseを飛ばす進行、負時刻/境界/中間/末尾、reset後巻戻しは実binary41項目でB14-4後とconsole一致。両Release/関連検査build警告0/エラー0。[B14-5-Result.json](refactoring/B14-5-Result.json)。
- UnityUtility.GetFullPathName/LerpVector3/LerpQuaternionは既存の小さな境界を維持し、Recorder経由の対応付けとpose検査で確認した。公開DTOも型/名前変更の利益がないため維持する。次はMovementPlayerUI。配置なし。


## B14-6: MovementPlayerUIの編集操作境界（2026-09-27）

- Cancel listener本体をCancelEditingへ同文抽出。Save/Openや公開settingBackupの順序は保持。
- 実UI部品のonValueChangedとボタン経由で9項目追加。通常編集→Cancelのpath/offset/PlayersPlace復元、SaveのMovementPlayerOptions→Options順、Openのdefault SaberとReload1回、Close状態を検査。保存とReload境界だけspyで実設定に書かない。
- 既存不整合を再現: CancelがSaber Enabledを復元しない。またmovement backupの代入先がsaberFileNameで、通常はInputField.text変更callbackが正しいpathを戻すため目立たないが、表示文字がbackupと同じ状態でmodel側pathが変更されていると戻らない。OBSERVEとして固定し次ブロックで修正。
- 入力742項目のconsoleが変更前後一致、両Release/検査build警告0/エラー0。検査初版のPlugin型衝突は明示aliasで修正してから実行。[B14-6-Result.json](refactoring/B14-6-Result.json)。配置なし。


## B14-7: Cancel復元の修正とB14到達点（2026-09-27）

- Cancelのmovement backup代入先をmovementFileNameに修正。Saber EnabledはsettingBackupで開始値を保存し、Cancelでmodelとcheckboxの両方へ復元する。Save/Openの作用順は変更しない。
- B14-6のOBSERVEを正常期待に変更し、旧コードでSaber Enabled復元の失敗を確認。修正後InputNative 742項目成功、表示文字が変わらない場合のmodel-only pathも復元。Recorder41項目はB14-5後とconsole一致。
- 両Release/関連テストbuild警告0/エラー0。[B14-7-Result.json](refactoring/B14-7-Result.json)。
- B14ではbinary解析、Transform対応付け、時刻進行、UI編集境界を整理。単独model、失敗/空/短い/途中切れデータ、Cancelの既存不具合を個別コミットで修正した。scene離脱・model交換中のawait結果反映とControllerのloading flagはB19の所有関係整理へ残す。
- 実ChroMapper操作/設定書込/配置なし。次はB15のNaluluna/BlendShape。


## B15-1: Avatarイベントの変換境界（2026-09-27）

- LoadEventDataからBuildEventTimelineへ変換本体を同文抽出。file時刻判定、設定反映、VRMへの結果反映、public JSONモデル/APIは保持。sort方法や同時刻順の仕様は変更していない。
- JSON fixture＋実VRM clip/Blinkerで18項目。固定9時点、transition speed、noBlink/noDefault設定、Neutral変更、中間強度、末尾、巻戻し、値解析、timestamp cache、空eventsを確認。SetValuesのみspyで実顔描画とは分ける。
- 既定Listをinstanceへ参照代入してAddするため共有既定が増え、Reset/再読込でも累積する問題を再現。public LoadFromJsonに有効JSON→不正JSONを渡すと前のobjectでtrueになる問題もOBSERVE記録。修正は後続ブロック。
- 18項目console前後一致。両Release/関連検査build警告0/エラー0。[B15-1-Result.json](refactoring/B15-1-Result.json)。配置なし。


## B15-2: Naluluna既定Listの所有（2026-09-27）

- constructor相当field初期化とLoadEventDataの4代入をList copyへ変更。public static readonly List自体の型/内容/外部から既定を設定する入口は維持。
- B15-1の共有汚染期待を正常期待へ変えて旧コードで失敗を確認。修正後20項目成功し、再読込の非累積、別instanceの初期値、片方のlist変更が他方/既定へ伝播しないことを確認。
- 正常イベントの固定時刻/強度/補間は同じ。両Release/関連検査build警告0/エラー0。[B15-2-Result.json](refactoring/B15-2-Result.json)。不正JSONの旧object保持は次ブロック。配置なし。


## B15-3: 不正JSONと欠損イベント（2026-09-27）

- LoadFromJsonのcatchで前回objectを破棄しfalseを返す。null event、空の設定key、欠損valueは無効項目として無視し、有効な項目の変換を継続する。数値のfallbackやunknown keyの扱いは維持。
- public JSONの正常→不正入力で旧コード失敗を確認。修正後23項目成功し、null混在でも元の9時点を維持、次の正常JSONで回復する。両Release/関連検査build警告0/エラー0。[B15-3-Result.json](refactoring/B15-3-Result.json)。
- LoadEventDataが空/欠損fileでfalseを返した後も既に適用したtimelineを保持する既存方針は、この修正では変更していない（_nalulunaAvatarsEventEnableは再生側で参照されていない）。削除時にNeutralへ戻す等の仕様を推測で混ぜない。描画・配置なし。


## B15-4: BlendShape前回値の所有（2026-09-27）

- beforeKeys/beforeStrengthを呼出元リストのcopyとして保持。Setup時に比較状態を初期化し、同じ値でも交換先proxyへNeutralを適用する。VMC由来の出典・著作権・MIT記載は維持。
- 元のlistを再利用してstrengthを変える正常期待が旧コードで失敗。修正後は28項目成功（値/キーの外部変更検出、同値copyでの無駄な再送信なし、proxy交換後Neutral反映を追加）。
- 編集時に改行escapeが文字列として入りcompile errorになったため修正。最終`corrected`の両Releaseと検査buildは警告0/エラー0。[B15-4-Result.json](refactoring/B15-4-Result.json)。未検証buildを成功記録に含めない。
- proxy.SetValuesはspy、実顔描画ではない。配置なし。


## B15-5: Avatarイベントの適用先cache（2026-09-27）

- file更新時刻だけのcacheに、適用先BlendShapeControllerの参照を追加。model交換後は同じfileでも変換して新controllerへ適用する。target/clipが未準備ならtimestampを確定せずfalseで待つ。
- ResetEventDataでtarget参照も解除。timestamp方式そのものや同時刻のfile内容変更検出は変更していない。
- 交換先controllerにtimelineが入る正常期待は旧コードで失敗。修正後33項目成功し、targetなし、clip準備前、準備後の同時刻再試行も検査。両Release/関連検査build警告0/エラー0。[B15-5-Result.json](refactoring/B15-5-Result.json)。
- 実顔描画/配置なし。完全なscene終了時参照解放はB19の確認にも含める。

## B15-6: BlendShape変更判定の分離とB15節目

- SetFaceの比較だけをFaceValuesChangedへ移し、順序に依存しない従来の比較、ログ文字列、値コピー、適用順を維持。VMC由来の先頭出典・MIT表記は維持。
- 両Releaseと関連テストを実行。AvatarEventChecks 33項目はB15-5と全文一致、Command 31,398、Input 742。実顔描画は未確認、SetValues境界の値検証。
- B15で共有defaults、呼出元リストcache、モデル交換後の未適用、不正JSON/空要素を回帰付き修正。ファイル時刻cacheと空ファイル時の既存timeline保持は維持。
- deferred runnerの既存InputSystem Editor例外はB20に残す。シーン寿命はB19。DLL配置・実アプリ操作・サブエージェントなし。

## B16-1: WindowのWin32境界

- 公開PInvoke/tuple/辞書は維持。内部IWindowApiと既定Win32WindowApiを追加し、既存7呼出先だけを置換。計算・戻り値の変更なし。
- 代替APIで16項目成功。タイトル、style、半分のサイズ、負の座標、Z順、aspect、cache、foregroundを確認。旧/SDK Release成功、各0警告/0エラー。
- 観測: xまたはy片方が0でも移動を抑制、存在しないwindowも成功、SetWindowPos失敗も成功かつ未適用sizeをcache。B16-2で別修正する。
- Win32実行/実モニター/DLL配置なし。deferred runnerの既存InputSystem Editor診断はB20対象。

## B16-2: Window座標と失敗時状態

- x/yの片方が0でも移動可能にし、乗算overflowによる誤ったNOMOVE/NOSIZEを解消。両方0は既存呼出元が使う「移動なし」の契約を維持。
- window未取得/rect取得失敗/title変更失敗/移動失敗はfalse。未適用sizeをcacheしない。NOSIZE時は実測値。aspectは不正寸法/未作成stateを無視し、cache未登録でも処理可能。
- 正常期待テストは旧コードでsingle-zero positionに失敗。修正後23項目と両Release成功。fake境界のみで実デスクトップ操作なし。
- Win32の公開ABIとstyle復元規則は維持、実モニター/OS操作はユーザー確認。DLL配置なし。

## B16-3: 複数画面のカメラ割当

- 各ケースで重複する3モード×2slotの代入をSetCameraTargetsへ。同一のカメラ、順序、Reload回数を保持。
- 新規MultiDisplayChecksで3種の割当/rect、保存/Reset、単一・自plugin・他windowのfocus、生成中の停止を検証。15項目の前後全文一致、両Release成功。
- native Cameraは隔離Unity内で生成、Win32/Reload/Options保存は代替。実画面・実設定を変更しない。生成coroutineと画面数の条件は後続ブロックで確認。

## B16-4: Displayの生成境界

- 内部IDisplayApiはCount/IsActive/Activateだけを公開、既定実装は元のUnity呼出。UIの画面数も同じ窓口に接続。
- 生成順、保存layout適用、window再利用、最大/不足画面、例外/取消を追加し25項目成功。両Release成功。実monitor/windowの操作なし。
- 既存問題: coroutine例外/DisposeでcreateDisplayActiveが残り、Activate済みdisplayで再試行不能。2画面で両optionがtrueだと存在しない3番目へlayoutを送る。後続で正常期待へ修正する。

## B16-5: 画面生成の寿命・失敗・容量

- try/finallyと生成tokenで例外/Dispose/OnDestroy時に自分の生成中状態だけを解除。自身でActivateしたDisplayを記録し再利用、他者が既に使うDisplayは取得しない。
- Win32側の新規window設定が失敗したらactiveWindowを増やさず終了し再試行可。rename後の位置失敗もknown handleで再試行する。
- 2画面で両optionが残ってもSubを優先し、存在しない第三targetへ送らない。公開option値自体は変更しない。
- 旧実装で失敗時busy解除の正常期待が失敗。修正後28項目・両Release成功。実Display/Win32はfake、全シーン終了の結合はB19、実モニターはユーザー確認。

## B16-6: 複数画面UI

- 製品変更なし。実Toggle/UI/Closeの9項目を追加しInputNative全体751成功。1画面の案内、2画面の相互選択、3画面の両選択、生成済み画面の保持を確認。
- 既存のUI callback規則は維持。productはB16-5の両Release結果、今回はtest buildとUI関連全体を実行。実monitorはfakeで設定保存も実行しない。

## B16-7: レイアウト失敗の反映

- Saveは全windowの寸法取得を確認してからOptionsへ反映。Resetはnative操作成功後に保存値を初期化。rename失敗ではwindowInfosの名前を変更しない。
- 旧コードで取得失敗後の保存値保持に失敗、修正後32項目と両Release成功。Resetの途中でnative操作が失敗した場合、先に動いた実window自体のrollbackは行わずfalseを返し保存値を維持する。
- B16全体: Window23、Display32、UI9（Input751）の主要境界を自動確認。実モニター/Win32実動作/全シーン接続はユーザー確認とB19。再開メモ・開発案内を更新。DLL配置なし。

## B17-1: OSC送信契約とtransport境界

- OscClientに内部socket factory constructorを追加、公開constructor・外部由来encoder・元のCP932/出典commentを維持。
- 127.0.0.1の専用ephemeral portで23項目成功。/camera/info、string Camera、10float、80byte固定golden、5overload、1call1packet、再接続で旧socket破棄、終了後停止、失敗/復旧を確認。
- 不正IPのconstructor例外後に確保したsocketが開いたままであることを観測し検査側で解放。B17-2で修正する。両Release成功。外部OSC受信機/DLL配置/実アプリ操作なし。

## B17-2: OSC構築失敗時の解放

- Socket確保後のbroadcast設定/IP解析/port生成/Connectをtry-catchで囲み、例外時はSocketをDisposeして参照を外し同じ例外を再送出。
- B17-1で実Socketの未解放を観測済み。正常期待へ反転し、port不正/IPv4 socketとIPv6 loopbackの接続失敗も追加して25項目成功。両Release成功。encoder/データ形式/例外の呼出元への伝播は維持。
- CP932と原出典commentを保持。外部機器・DLL配置なし。

## B17-3: OSC頻度と外部コードの確認

- 製品変更なし。Updateでカメラのみ・時刻とカメラ同時・安定状態を追加し、送信呼出0/1/2回の既存動作を固定。Input760項目成功、product buildはB17-2の両経路を参照。
- OscControllerは23→25項目の実loopbackで状態遷移と出力が確認でき、現状維持。Encoder/DataTypesは全ソースを確認し外部由来のアルゴリズムを変更しない。ASCII固定送信/単一thread/上限をOscBoundaryに記録。
- 出典元はCameraPlusとOscJack。現在のupstreamのライセンス表示を参照し、取り込み時のcommit不明は不明のまま保持。ライセンス資産全体の確認はB20。外部機器・broadcast・DLL配置なし。

## B18-1: パッケージ命名の分離

- 名前・タグ置換・拡張子・Map ID抽出をPackageExportNamingへ同文移動。公開定数/DTO/Controller入口は維持、旧csproj Compileを同時更新。
- 新規PackageExportChecks 39項目の前後全文一致。3形式の配置、ZIPとfolderのJSON byte一致、UTF8 BOM、metadata先頭/既存値除去、Movementsと未知値保持、元file不変、parse失敗で既存ZIP保護を確認。両Release成功。
- 観測: previewは未正規化Map ID、NaN BPMが通る、名前..が通る。現時点では既存動作として固定し、出力計画分離後に別修正する。隔離fixtureのみ使用。

## B18-2: パッケージ出力計画

- BuildExportItemは元fileの読み込みだけを担当し、JSON文字列とrequestからの3形式の相対名/metadata JSON生成をPackageExportPlan.Createへ同文移動。計画は作成後に外部から書き換えできない値を保持。
- 新規planはI/Oを持たず、未使用metadata除去/未知値DeepClone/Formatting.Indented/BOMを従来どおりに維持。39項目はB18-1と全文一致、両Release成功、旧Compile追従。

## B18-3: パッケージ書込の分離

- folder/ZIP/timestamp処理をPackageExportWriterへ移し、Controllerはplan作成→書込の入口に限定。内部write delegateでI/O失敗を注入可能にした。公開入口と正常なbyte出力は保持。
- 正常39項目を維持し実ファイルへの途中書込例外2項目を追加、41項目と両Release成功。既存ZIPはpartialへ上書きされ、folderはpartialのまま残ることを確認。次ブロックで失敗時保護を修正する。

## B18-4: 出力の確定と失敗保護

- 同じ保存先にGUID付き一時出力を作り、ZIPは完成/flush後にReplaceまたはMove、folderは完成後にtimestamp名へMove。既存directory/fileとの命名衝突はsuffixへ進める。内部entry名を検査し、..や絶対/区切り文字付きの出力計画を拒否。
- B18-3の途中失敗再現を旧ZIP保持/partialfolderなしへ変更。新規ZIPの失敗、実FileShare.None lockでの確定失敗、temp除去、不正名、相対path戻り値を追加し46項目成功。両Release成功、BOM/JSON/ZIP entry契約は維持。
- 差分レビューで相対入力に対する戻り値の絶対化を検出し、既存形式を保持するよう同ブロックで補正して再検証。cleanup自体に権限等の失敗があればwarningを出して一時出力が残り得るが、旧出力は先に破壊しない。
- compatibility検査で一時directory名の長さにより272文字となるWindowsパスの失敗を検出。一時directoryはGUIDの全byteをURL-safe Base64の22文字で表し、最終timestamp名より長くならないように補正。pathfixで同じ相対path検査を再実行した。

## B18-5: パッケージ入力の確定前検証

- formでBPM/Duration/AvatarHeightのNaN/±Infinityを拒否、planも直接requestの非有限値を拒否。有限値の範囲に新しい最小値等は設けず、既存契約を維持。
- default formの読込条件と揃えて、出力直前にもMovements配列を確認。UIを開いた後にsourceが別JSONへ変わっても誤ったpackageを確定しない。null requestはArgumentNullException。
- B18-1から観測したNaN受理を正常期待へ修正。3field×3非有限値、直接request、不正sourceで旧ZIP保持を追加し57項目・両Release成功。

## B18-6: preview名と安全なpath部品

- form用の命名入口を1つにし、requestと同じMap IDの小文字化/文字field trim/BPM数値表記でpreview・ZIP既定名を決定。書込先の判断を表示文字列から復元しない方向へ整理。
- .や..はunnamed、Windows device名は_を前置、末尾dot/spaceは除去。通常のタグ/不明タグ保持と3形式は維持。
- B18-1のpreview不一致と..許可を正常期待へ変更。7つの危険/予約名とja-JP/de-DE/fr-FR×3形式のpreview/plan一致を追加、76項目と両Release成功。

## B18-7: UIの選択source保持

- ReloadDefaults成功時にsourcePathを保存し、BuildFormDataは一度だけ取得してScriptPath/SourceDirectory/OriginalFileNameを組み立て。sourceTextは表示専用とし、文字列のprefixを剥がして実pathを復元しない。
- 実UIの7項目を追加。旧コードでlabelを書き換えるとpathが変わることを観測、修正後は選択path維持。編集field/形式preview/ダイアログ取消時のwrite0/元file不変/Closeを確認。Input全体767項目、前後console一致、両Release成功。
- 最初のtest buildはFileBrowser参照不足で失敗し、実ホストの参照を追加後before-reference/afterで成功。ネイティブダイアログはspyで置換、実表示/外部書込なし。

### B18-8: Package解析境界と節目記録（2026-09-27）

- BeatSaver応答5種類、ID3種類、空IDで通信せず終了する1項目を追加。Package85項目・Command31398項目成功。通常UI767項目はB18-7で成功。
- B18の命名・metadata plan・出力writer・UIの責務を開発案内に反映。実HTTP、実ファイルdialog、実ChroMapper操作は未確認。配置なし。
- 次はB19。終了時の入力lease、遅延model読込、生成資源とscene所有権を小ブロック単位で検査する。Unity deferred harnessのEditor update警告はB20で検討。

### B19-1: 終了時の入力owner解除（2026-09-27）

- 入力欄のend/select同時発生時、5個のCameraMovement ownerがnative callbackを塞いだまま残る既存不具合を正常期待の検査で再現。
- 終了専用処理は5ownerの未配信要求・記憶状態を破棄し、native解除を直接queueして即時処理。通常の入力欄切替の保留仕様は変更なし。他ownerの保留要求は処理し、既存blockerを解除しない。
- 正常終了・end/select同時・繰返し終了・他ownerの制限/要求を含むInput770項目、両Releaseビルド成功。実ChroMapper操作・配置なし。

### B19-2: 保持中キーの終了とpeer再有効化（2026-09-27）

- Plugin有効のままShutdownするとentryのcanceled→Deactivateが他2モードを再有効化する既存動作を再現。3モードそれぞれの終了専用guardで抑制。
- 通常Deactivateは従来どおりpeerを復帰。callback順、状態clearの順、繰返し終了、dispose、永続Orbit座標は既存検査を維持。入力770項目・両Releaseビルド成功。
- cursor操作は代替境界で記録、実ChroMapper操作と配置なし。

### B19-3: Recorder同期Readerの分離（2026-09-27）

- metadata/binary解析をMovementRecordReaderへ分離。public async入口と失敗時ログ方針は維持し、worker開始前にrecord個数・index配列・origin・結果listを取得する。
- workerは実行中にOptionsやControllerの新しいlistを読み直さない。要求全体の取消/確定境界は次のB19-4で対応する。
- 旧Compile一覧追加、両Releaseビルド成功、既存41項目の前後出力一致。実Recorder機器・実モデル描画・配置は未実施。

### B19-4: Recorder要求の取消と確定（2026-09-27）

- SetMovementDataAsyncはpath/scale/pattern/originを要求開始時に取得し、metadata・mapping・framesを要求ローカルに保持。有効な要求と生存modelを確認してから公開fieldへ確定。
- CancelPendingLoadはbusy・再生・cacheを解除。旧処理のfinallyが新要求のbusyを消さず、旧binary結果も新listへ書かない。missing fileでは以前のrecordingを再生せず、破棄済みboneはUpdateでskip。
- 完了順・設定変更・path変更・cancel/retry・target破棄・reader例外・同一file再開の16項目を追加。既存binary41項目を含む57項目・両Releaseビルド成功。scene側の取消接続は後続B19で実施。

### B19-5: 部分初期化と破棄済み参照の終了（2026-09-27）

- Start前のShutdownがSubCameraRectActionのnull参照で止まる条件を再現。rect操作・OSC未生成・peer action破棄済みを許容し、main camera破棄済みでもpreview設定/FOVの復元を継続。
- 専用8項目、既存Input770項目・Command31398項目・両Releaseビルド成功。専用検査ではcursor/ScriptMapper終了はspy、その他の自動検査との証拠範囲を区別する。
- 共有staticのscene所有権、生成resourceの破棄、遅延callbackは引続きB19対象。実機操作と配置なし。

### B19-6: runtime所有権と最終終了（2026-09-27）

- BeginRuntimeで旧ownerを終了してからstatic状態の使用権を移す。終了済みControllerのUpdate/Reload/OnDestroyを無効にし、0.5秒のStart待機後にも所有権を検査する。
- 最終ShutdownにRecorder取消・OSC切断・Bookmark解除・audio/SwapSides解除を集約。audioは実際に購読したinstanceを保持。通常Disableでは再利用可能な入力と所有権を残す。
- 旧sceneの遅い終了、新sceneの入力維持、繰返し終了、再入場を含む15項目・両Releaseビルド成功。実scene切替、model callback、生成resource終了は別の確認範囲。

### B19-7: CameraModelLoaderの分離（2026-09-27）

- 通常Avatar/VRM/Saber/Recorderのcoroutineと表示適用を専用CameraModelLoaderへ移動。公開入口・状態field・読込要求順は維持。所有Controllerの状態へ参照を付け替え、MonoBehaviour.DestroyをObject.Destroyへ明示。
- 旧Compile追加、両Releaseビルド成功。通常Avatar/Saber18項目前後一致、Command31398項目成功。遅延完了の修正は次の独立ブロックで扱う。

### B19-8: 通常Avatar/Saber要求の寿命（2026-09-27）

- 旧Avatar結果を新path名で記憶する不具合を正常期待で再現。読込要求のpath/ID/現在ownerを照合し、取消・変更・終了後のmodelを破棄。Capture成功後に公開stateを確定。
- Reload/Shutdownからpending要求を取り消し、旧callback/finallyが新しいbusyやmodelを変更しない。欠損modelは同じpathでも再読込できる。
- 制御したcallbackで19項目追加、37項目・両Releaseビルド成功。native AssetBundle処理自体の資源解放は別ブロックで確認する。配置なし。

### B19-9: VRM/Recorderの呼出側寿命（2026-09-27）

- VRMの例外時にbusyとcache pathが残る既存不具合を再現。成功してmodelが存在するときだけpathを確定し、finallyは自分の要求だけを終了する。
- Recorderはmodel待機から要求IDで管理し、重複・取消・option/path変更を検査。旧失敗は新busyへ影響させず、取消は取得したhelperへ送る。partial setupのclock未生成を許容。
- 呼出側19項目、既存Avatar/Saber37・終了15項目・両Releaseビルド成功。実VRM/Recorder機器・モデル描画は未確認。配置なし。

### B19-10: native AssetBundleとmodel転送（2026-09-27）

- 独立したAssetModelLoadOperationがnative完了までBundleを所有。Coroutine取消は受取を止め、後続native完了でBundleを解放。callback例外・受取先なし・生成失敗では未転送modelも破棄し、callbackを二重に呼ばない。
- 最初のfixtureは2021.3.45f2 Editor単体でもFile/Memory互換性エラー。version除外でも同じ。既設2021.3.16f1の別隔離projectで生成したfixtureを45f2で正常に開けることを確認して検証継続。原因は未確定で製品バグとは区別。
- native-reproduceで実際の取消後Bundle残留を再現。修正後は実Prefab14項目、上位37項目、両Releaseビルド成功。再現手順をInputNative READMEへ追加。Userの実Avatar/Shader描画やDLL配置は行っていない。

### B19-11: Bookmark overlay資源（2026-09-27）

- Bookmark Linesのcontrollerを破棄してもhost配下の専用cameraとstack要素が残る不具合を再現。生成時のhost/stackとlayer bitを保持し、自分のcameraだけ解除・破棄する。
- culling bitは自分の最終書込値と一致するとき元へ戻し、別layer bitを保持。本体camera先行破棄でも安全に解除する。
- 実Unity GameObject破棄を含む14項目・両Releaseビルド成功。URP stack getterは検査用listを返すため、URP描画そのものの証拠ではない。配置なし。

### B19-12: scene形状生成の分離と特性化（2026-09-27）

- Start内の簡易Avatar生成とpreview camera/矢印生成をCreateSimpleAvatar/CreatePreviewCamerasへ同文移動。順序・座標・色・既存collider・maskは変更しない。
- 3種のNo UI設定で5部位・camera名/active/clear flags・mask・矢印階層・Trail・4個の独立materialを確認。24項目・両Releaseビルド成功。
- 現状のShutdownでは生成形状・materialが残ることも検査で固定した。修正は次の独立ブロックで実施する。実機描画と配置なし。

## B19-13 — scene生成資源の所有と解放

- SceneResourceScopeで専用GameObject、追加Component、Material、otherTracksへの追加、既存Measure Linesのlayer変更を所有する。終了時は自身の追加だけを逆順で解放し、他所有者のtrackと変更済みlayerを保持する。
- カメラ・簡易Avatar・矢印のMaterialは生成時に登録し、sharedMaterialを設定して暗黙cloneを避ける。Bookmark overlayは非activeでも明示Shutdownする。
- 初期化途中の失敗後と二重終了を含むscope 12項目、3設定のgeometry 24項目、両Releaseビルドに成功。実ChroMapperの表示・scene遷移は未確認。DLL配置なし。

## B19-14 — 読込済みモデルの寿命

- 通常Avatar/Saberをscene資源へ登録し、所有したstatic cacheだけを最終終了時に解除。VRMはinstanceごとに受理済みmodelを保持し、Disposeでcancel・破棄・共有state解除を行う。旧ownerのDisposeは新ownerのmodelを維持する。
- RestoreTransformsは未設定snapshotと破棄済みboneを読み飛ばす。VRM26項目・通常モデル41項目（追加10）と両Release成功。VRM読込/applyは制御fixture、実機描画は未確認。

## B19-15 — 初期化待機と失敗

- StartをRunInitializationとInitializeSceneに分け、途中例外/iterator破棄はfinallyでShutdownする。元の例外を隠さず、初期化途中の入力・Updateは止め、Reloadは成功後へ保留する。
- Controller終了21項目、実Startの欠落hostでの自動解放を含むscene資源13項目（追加7）と両Release成功。実ChroMapperでのscene入退場はユーザー確認待ち。

## B19-16 — Packageパネルの要求寿命

- BeatSaver読込のiterator/Coroutine/要求tokenをパネルが所有する。再要求・Reload・Close・外部hide・Destroyで停止とDisposeを行い、古いtokenやMap IDのcallbackを拒否する。
- 実HTTPの代わりに制御iteratorで終了と遅延hash/error callbackを検証（追加7）。InputNative777項目と両Release成功。実サービス接続は未確認。

## B19-17 — UI全体の所有・終了

- UI.Disposeは自身のicon資源とExtensionButton登録だけを解放する。再登録前に旧UIを閉じる。icon streamはusingで閉じる。
- ShutdownMenusでplugin panelの編集・入力capture・通信を閉じ、専用rootを破棄する。再AddMenuにも同じ終了を適用。入力の再EnableはController終了中に抑え、途中初期化の未設定actionを許容する。Bookmark editor Closeはroot破棄後もsession/previewを解放可能にした。
- UI資源10、Controller終了21、InputNative777と両Release成功。host menu全体の表示・実操作は未確認。

## B19-18 — Pluginとsceneの接続

- Plugin ownerを1つに限定し、Init/Exit重複と部分失敗を片付ける。sceneLoaded/sceneUnloadedは対で購読・解除し、所有scene handleに限定して閉じる。無関係なadditive sceneは維持する。
- EnterEditorは旧runtimeを閉じて専用rootを作成し、menu生成失敗でもrootを破棄する。古いPluginのExitは新ownerへ触れない。
- 14項目と両Release成功。SceneManagerの実購読・Unity生成破棄を検査し、PatchAll/shader/UI生成は制御境界。実ChroMapper scene遷移は未確認。

## B19-19 — 本体状態の復元

- SceneResourceScopeに値単位の所有を追加。元値と最後に書いた値を保持し、終了時に一致する項目だけを戻す。外部が同じ値を書いたケースは判別できないという比較方式の限界を残す。
- grid offset/orderと登録辞書、Spectrogram側、主cameraの対象layer bit、PlayersPlace Y、scroll反転、Bookmark widthを復元。座標の他軸・他layer・後から変更された値は維持。CameraMovementによるAvatar layer切替も同じ窓口へ。
- native host状態16、Command31398、Bookmark73、Input777と両Release成功。実scene表示は未確認。

## B19-20 — ScriptMapper手動実行の再入場

- SaveAndRunのowner token/revision/contextを開始要求時に捕捉し、終了処理も同じownerに限定。Shutdownは手動handleを解除し、旧C#待機coroutineも次のframeで退出できる。旧Python finallyは新しいprocess fieldを消さない。
- 開始前と保存待ち中の旧iteratorが新しい手動要求へ干渉しない9項目を追加し、Runtime134項目と両Release成功。
- 既存の「生成workerは同時に1つ」の契約は維持。停止中のworkerは取消・fault観測し、次のTickで回収するまで1件保持する。host stubと専用Python childによる検査であり、実アプリの生成操作は未確認。

## B19-21 — 永続runnerと入力周辺

- CoroutineStarterはUnityの破棄済み判定で再作成し、Plugin ExitではStopAllCoroutinesと専用root破棄を行う。旧OnDestroyは新instanceを消さない。
- DragWindowControllerは有効なruntime/canvasがある時だけ既存の座標計算と通知を行う。cursorが外部からunlock済みでも本体SetLockStateの抑止flagを解除する。
- native coroutineとdragを含む10項目、両Release成功。実アプリ操作は未確認。

## B19-22 — 統括整理の節目検査

- HEAD 614f793で両Releaseビルドと主要5系統を確認。Command 31,398、Bookmark 73、Input 777、ScriptMapperInputs 127、Runtime 134が成功。
- Avatar・Recorder・OSC・Window・Package・所有資源を含む追加21系統もすべて成功。件数はB19-22-Result.jsonへ記録。各検査は隔離Unityを直列起動し、実ChroMapperを操作していない。
- ホストPlayer版InputSystemのEditor update-typeエラー、およびB19-10のfixture AssetBundle生成版の制約は既知の検証環境制約として残す。assert成功と実機表示・無警告ログは同義ではない。
- 後続は最終点検で見つかったVRM未読込時のSpring Bone設定保護とB20。DLL未配置。

## B19-23 — VRM未読込時の設定操作

- More Settingsからモデル未読込時にもSpringBoneEnableを呼べる。実メソッドの隔離検査でNullReferenceExceptionを再現したため、Unityの破棄済み判定を含むavatar/rootの保護を追加。
- 設定値は従来どおりOptionsへ保持し、次回読込で適用する。既存モデルのSpring Bone ON/OFFも維持。4項目追加してVRM30項目成功、両Releaseは警告・エラー0。
- B19-22の全26系統と本ブロックの関連検査によりB19のローカル自動検証を完了。実機のシーン再入場・モデル描画・入力共存等はユーザー確認待ち。次はB20。

## B20-1 — ビルドの入口と未配置package

- 旧csprojへLangVersion=latestを明記。外部からの言語上書きなしのRelease Rebuildが成功。SDKの巨大な1行XMLを整形し、XML読込後のOuterXml一致で意味の不変を確認。
- build-package.ps1へ-NoDeployと-PackageDirectoryを追加。新規出力先だけを受け付け、古い成果物の混入を防ぐ。既定のDLLコピーは維持し、-NoDeployは両内部コマンドへfalseを渡す。
- 旧Release/SDK Release/ILRepackの成功、ZIP内DLL hash一致を確認。配置先DLLは開始時の3615FDE9…DFDのまま。結合DLLのロードとライセンス同梱は後続ブロックで確認する。
- 旧MSBuild Rebuild後のSDK incremental buildでは、旧compilerが作ったCore DLLを再利用し基準hashが変わることを検出。packageの最初のSDK buildをRebuildにして、SDKで生成した基準Core hashへ揃えた。最初の成果物とログは比較用に保存し、確定検査はpackage-rebuiltを使用。

## B20-2 — 配布物・資産・ライセンス

- 既存UniVRM/CameraPlus/Lolighter/VMC/OscJackとCoreのライセンス本文、THIRD-PARTY-NOTICESを同梱。元import commitやアイコンの原本が不明な点は明記し、由来が完全に確定したとは扱わない。
- 共通MSBuild targetで旧・SDK両経路の文書を揃え、C#標準のREADME・ILRepack表記・Shader生成後のロード検査手順を更新。旧配置を伴うtargetは実行せず、文書targetだけ隔離出力へ実行した。
- 両ビルド、SDK未配置ZIPの10ファイルと全内容hash、両経路の文書一致を確認。B00から8 DLL・3埋込資産・配置先DLLのhashは不変。結合DLLのロード検査はB20-3へ。

## B20-3 — 再現可能な最終検査と結合DLL

- tools/RunRefactoringChecks.ps1で主要5系統・追加21系統・PackageNativeを直列実行。全27系統成功。両Releaseは言語指定上書きなし・配置無効、6検査projectも警告/エラー0。Core hashは基準と一致。
- PackageNativeは指定した結合DLLから全1,040型をロードし、19項目成功。Plugin.Initや実ChroMapperは起動していない。旧DLL1,104公開/継承向け署名は欠落0、現在1,106。CecilのModuleを含む型数は1,041。
- CheckPackageで旧/SDKの署名・参照一致、3製品資源/Coreデータ、結合9依存物の型、外部参照/重複なしを照合。metadataをB20-3-Package.jsonへ保存。実ソース85ファイルと旧Compile一覧も一致。
- tests/READMEへ再現手順・fixture前提・既知Editorログ・実機未確認範囲を記載。最終処置はB20-4の全ファイル対象一覧と開発/再開文書の整合性確認。

## B20-4 — 全ファイルと開発・再開文書の最終照合

- 全329追跡ファイルの処置を決定し、静的確認・自動検証・外部資産の照合を区別。未処理0、製品ソース85件と旧Compile登録一致。古い検査説明/行数/複数証拠参照も補正。
- RefactoringReviewへ保持した契約・所有境界・実機残件を集約。DevelopmentGuideとResumeをB20後の状態へ更新。文書115相対リンク・証拠JSONを照合。配布READMEだけignore例外にし、DLL出力は引き続き除外。
- 依存DLL・製品資産・配置先DLLの39件をB00 hashと再照合して不変。Core sourceも変更なし。今回の再開ではサブエージェント/配置/push/merge/reset/実ChroMapper起動は行っていない。
- 承認されたローカル実装・自動検証は完了。必要な実機結果が揃うまでは計画全体の実機確認込みの完了とはしない。次の作業はユーザー確認結果への対応、または別途承認された機能整備。

## B21-1 — 実機指摘: ブックマーク操作パネルの見た目を復元

- ユーザーが赤枠のキー一覧と高さ増加を指摘し、前ターンの修正計画に対して「キーバインド機能追加コミットの前のUIの状態が正しい姿」と指定。操作パネルの基準は76cb7b3。e82b6d0とB00基準、075f7bb配置時の旧DLLバックアップは既に750×84・キー一覧付きだったため、この基準のずれを明記する。
- 750×55へ戻してキー一覧とその更新処理を削除。キー割当・保存・F9/F10/F12/Insertの動作、ボタン座標・文字、Before/Afterは維持。継承Tooltipの除去は4ボタンの生成時に実施し、ポップアップを増やさない。
- 76cb7b3の寸法・配置・文字設定27文と修正後が一致。他UIの製品ソース変更なし。前ターンでは既存14 UIファイルと追加補助2ファイル、旧/基準/現DLLを比較し、リファクタリング中の追加レイアウト変更なしを確認。既存隔離画像5枚は2枚がSHA256一致、残り3枚は2/5/6画素・最大1/255の色差。実機の全画面比較を済ませたものではない。
- 更新した寸法検査は修正前DLLで失敗。修正後はCommandCheckNative 31,399、InputNative 777、BookmarkNative 73、UI lifetime 10、結合DLL loader 19項目（1,040型）に成功。旧/SDK Releaseと関連テストbuildは警告0・エラー0。
- package公開署名1,106、B00の1,104署名欠落0。3製品資源とCore埋込データを照合。Core DLL hashはB00と一致。詳細は[B21-1-Result.json](refactoring/B21-1-Result.json)、ログ・修正版packageはartifacts/refactoring/B21-1-20260927/。
- DLL配置は2026-09-27のユーザー指示で許可済み。ブロックの検証・コミット後に停止確認とバックアップ・SHA256照合を行い、配置結果は同成果物directoryのdeployment.jsonへ記録する。ChroMapperの起動・操作と修正版の実機確認はユーザー担当。

### B21-1のユーザー実機確認

- 2026-09-27、7fcbf6fの修正版DLLを配置後、ユーザーから「問題有りません。現状で一旦コミットして下さい」と報告・依頼。ブックマーク操作パネル復元について問題なしとして記録する。
- 配置先のSHA256は290C1B40BCDBFF4E32A5D76CF2D2B1FB90CBE3FCBAAD5256A4C2F892BA1ED4B5で、検証・配置記録と再一致。コードは7fcbf6fのまま、今回は確認結果と引き継ぎ文書だけを更新。
- 残りの実機項目をすべて試験した報告とは扱わず、確認済み範囲をブックマークUI復元に限定する。実装変更がないためビルド・自動検査の再実行は不要。

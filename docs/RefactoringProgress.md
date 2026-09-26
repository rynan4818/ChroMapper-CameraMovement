# リファクタリング実施記録

作業ブランチ: `refactor/cameramovement-incremental`

[計画](RefactoringPlan.md) / [対象一覧](RefactoringCoverage.csv)

2026-09-26に計画と、各小ブロックの検証後にローカルコミットする運用の承認を受けた。各ブロックのコミットを復帰先とし、未確認の変更を後続ブロックへ重ねない。復旧が必要になった場合も、未コミット作業を保全し、対象コミットと操作を説明する。

## B00 — 変更前の基準取得（2026-09-26）

状態: 基準取得完了。旧形式ビルドの既存問題1件は、下記の明示条件で切り分け済み。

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

次の小ブロックはB01-1（Tooltip除去の共通化）。B00のコミットを完了してから製品コードを変更する。

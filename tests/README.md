# リファクタリングの検証

製品コードを変更したら、[開発案内](../docs/DevelopmentGuide.md)で関連境界を選びます。全体の節目では主要5系統と追加21系統をまとめて実行します。実ChroMapperの操作・モデル表示・URP設定・他プラグイン・モニター・外部機器はユーザー確認です。

## 前提

- .NET Framework 4.8、.NET SDK、Visual Studio MSBuild。記録時はSDK 10.0.401 / VS 18。
- 対象ChroMapperの `ChroMapper_Data/Managed`。本体は起動しません。
- 隣接 `ScriptMapperCSharp/ScriptMapper.Core`。記録時commitは `9e15ab3509d3793f4cac7fb5757ae2b389244875`。
- [InputNativeの準備](InputNative/README.md)に従う隔離Unity 2021.3.45f2 project。ホストPlayerのInputSystem/TMP/UIを使います。UnityRunner.cs.txtをAssets/Editor/InputValidation.csへコピーします。フォントはローカル調達し、Git/配布ZIPに含めません。
- AssetBundleLifetimeChecksには同READMEの2021.3.16f1生成fixture `ownedmodels` が必要。製品資産と分けます。

作業directoryはCameraMovementリポジトリです。同じUnity projectへの検査を並行起動しないでください。各出力directoryは新規のものを指定し、失敗ログも保持します。

## 両ビルドと主要5系統

```powershell
$checks = @{
  ChroMapperDir = 'C:/TOOL/ChroMapper/ChroMapper/chromapper'
  UnityExe = 'C:/Program Files/Unity/Hub/Editor/2021.3.45f2/Editor/Unity.exe'
  UnityProject = '<用意した隔離projectの絶対パス>'
  MSBuild = 'C:/Program Files/Microsoft Visual Studio/18/Community/MSBuild/Current/Bin/MSBuild.exe'
  OutputDirectory = "$PWD/artifacts/check-01"
}
./tools/RunRefactoringChecks.ps1 @checks
```

旧Release Rebuild → SDK Release Rebuild → test build → test実行の順です。両製品ビルドは必ず `DeployToChroMapper=false`。SDKの再ビルドは、旧MSBuildで生成したCore DLLのincremental再利用を避けます。旧csprojもLangVersion=latestを明記済みです。

| 検査 | 実行環境 | 2026-09-27の成功件数 |
| --- | --- | --- |
| CommandCheckNative | Unity EditMode | 31,398 |
| BookmarkNative | Unity PlayMode | 73 |
| InputNative | Unity PlayMode | 777 |
| ScriptMapperInputs | Unity EditMode | 127 |
| ScriptMapperRuntime | net48 exe / 専用子process | 134 scenarios |

指定範囲だけなら `-Tests @('InputNative')` 等。製品ビルド済みの場合だけ `-SkipBuild` を指定できます。test自体のビルドは常に行います。`-Tests @()` は主要系統を実行しません。

## フレームを跨ぐ追加検査

主要系統へ全追加検査を加える場合:

```powershell
$checks.OutputDirectory = "$PWD/artifacts/check-02"
./tools/RunRefactoringChecks.ps1 @checks -AllDeferred -FixtureBundle '<ownedmodelsの絶対パス>'
```

個別には `-Tests @() -DeferredChecks @('VrmLoadChecks')`。実行メソッドは各classの `Run(string[])`。runnerはフレームごとにMoveNextを呼び、60秒で失敗にします。一般のUnity coroutineの入れ子yieldを解釈する仕組みではありません。

| class | 件数 | 主な境界 |
| --- | --- | --- |
| SplineDeferredChecks | 30 | Material / point / cancel解放 |
| SplineEditingLifecycleChecks | 20 | 編集開始・完了・取消 |
| VrmLoadChecks | 30 | 遅延結果・失敗・所有・Spring Bone |
| AssetModelLoadChecks | 41 | 通常Avatar/Saber読込 |
| ShaderResourceChecks | 9 | stream / bundle / material |
| MovementRecordChecks | 57 | binary・補間・取消・所有 |
| AvatarEventChecks | 33 | timeline・BlendShape |
| WindowChecks | 23 | Win32代替窓口 |
| MultiDisplayChecks | 32 | activation・保存・復元 |
| OscChecks | 25 | 実loopback UDP / byte列 |
| PackageExportChecks | 85 | カメラpackage出力・失敗・原子確定 |
| ControllerShutdownChecks | 21 | 初期化途中・終了・再入場 |
| ModelCoordinatorChecks | 19 | 読込要求・取消・旧結果保護 |
| AssetBundleLifetimeChecks | 14 | native bundle取消・受取失敗 |
| BookmarkOverlayLifetimeChecks | 14 | camera stack・layer復元 |
| SceneGeometryChecks | 24 | 生成形状・camera設定・破棄 |
| SceneResourceScopeChecks | 13 | 部分失敗と資源所有 |
| UiLifetimeChecks | 10 | パネル・入力lease・アイコン |
| PluginLifetimeChecks | 14 | scene接続・解除・重複入場 |
| HostStateLifetimeChecks | 16 | 本体の表示値を条件付き復元 |
| PeripheralLifetimeChecks | 10 | 永続runner・drag・cursor |

これらは判定数であり、別々の実機機能数ではありません。stub/Harmonyで制御した境界と実native object / process / UDPを使う境界は各fixture・ブロック記録に明記しています。

## 未配置ZIPと結合DLL

```powershell
./build-package.ps1 -ChroMapperDir $checks.ChroMapperDir -NoDeploy -PackageDirectory "$PWD/artifacts/package-01"
./tools/CheckPackage.ps1 -PackageDirectory "$PWD/artifacts/package-01" -CecilPath 'C:/Program Files/Unity/Hub/Editor/2021.3.45f2/Editor/Data/Managed/Unity.Cecil.dll' -OutputDirectory "$PWD/artifacts/package-check-01"
$checks.OutputDirectory = "$PWD/artifacts/loader-01"
./tools/RunRefactoringChecks.ps1 @checks -SkipBuild -Tests @('PackageNative') -PackageDll "$PWD/artifacts/package-01/Plugins/ChroMapper-CameraMovement.dll"
```

CheckPackageは両ビルドの公開/継承向け署名・参照・3埋込資産、結合された9依存物の型とCore resourceを照合します。保存してある旧DLLと比較する場合は `-BaselineAssembly '<旧unmerged DLL>'` を追加します。属性・全serialization契約・実行結果の完全なABI証明ではありません。

PackageNativeは未結合DLLへのfallbackがないことを確かめ、結合DLLの全型をUnityへロードし、Plugin entry属性・resource内容・依存重複を19項目確認します。Plugin.Initや実UIは起動しません。CecilにはModule型もあるため、B20のCecil型数1,041とnative型数1,040は同じ内容です。

## 結果と環境制約

`<output>/milestone/validation-<test>/console.txt` と `exit.txt`、Unity process exitを確認します。追加検査は `<output>/<class>/validation-InputNative/`。ビルドログ、Unityログ、画像、JSONも同じ出力に保存されます。成功メッセージだけで全ログが無警告とは扱いません。

Player向けInputSystem 1.7.0をEditorで使うため、PlayMode移行時に加えてframe更新中も `Unrecognized InputUpdateType: Editor` が記録されます。入力のassertとは区別し、ログを削除・一律抑止していません。実アプリの例外と推定しない一方、Editor互換が完全ともしません。依存DLLを差し替えて消す場合は別環境として入力検査を再実施します。

生成fixtureのUnity版制約はInputNative READMEにあります。CoreのPython golden互換は別repo側のRegression/SnapshotRegressionで確認します（B07の既存基準は保持、今回はCoreソース未変更）。

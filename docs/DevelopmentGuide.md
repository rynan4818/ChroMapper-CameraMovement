# 開発時のソース案内

CameraMovementの機能を変更するときに、入口・責務・関連検査を探すための案内です。
B20までの整理結果を反映しています。最新の状態・結果・残件は[実施記録](RefactoringProgress.md)、全追跡ファイルの扱いは[対象一覧](RefactoringCoverage.csv)、作業の区切りは[計画](RefactoringPlan.md)を参照してください。
本書は既存の作業規則や承認済み範囲を変更するものではありません。

## 機能から探す

起動・シーン接続は[Plugin](../ChroMapper-CameraMovement/Plugin.cs)、実行時の統括は[CameraMovementController](../ChroMapper-CameraMovement/Component/CameraMovementController.cs)、パネル・入力欄・入力抑制状態は[UI](../ChroMapper-CameraMovement/UserInterface/UI.cs)が入口です。
表の検査は関連する既存検査であり、その機能全体の検証済みを意味しません。

| 機能 | 入口・主な責務 | 関連検査・不足範囲 |
| --- | --- | --- |
| キー設定 | [InputSettingsMenu](../ChroMapper-CameraMovement/UserInterface/InputSettingsMenu.cs)がdraft編集・capture、[ShortcutCatalog](../ChroMapper-CameraMovement/Input/ShortcutCatalog.cs)がキー定義、[ShortcutBinding](../ChroMapper-CameraMovement/Input/ShortcutBinding.cs)が割当値の検証・表示、[CameraInputBindings](../ChroMapper-CameraMovement/Input/CameraInputBindings.cs)がInputActionの構築・再適用 | [InputNative](../tests/InputNative/)：既定キー、実InputSystemへの仮想入力、capture、UI、保存・Apply |
| mapping入力の制御 | [CoreInputPolicy](../ChroMapper-CameraMovement/Input/CoreInputPolicy.cs)が操作単位の制限、[CoreInputBindingInfo](../ChroMapper-CameraMovement/Input/CoreInputBindingInfo.cs)がキー表示・競合・既定キー情報、[CoreInputCallbackPatch](../ChroMapper-CameraMovement/HarmonyPatches/CoreInputCallbackPatch.cs)がホストcallbackを接続 | InputNative：許可・抑制、修飾キー、他owner、canceled、文字入力中の制限 |
| Bookmark | [BookmarkMenuUI](../ChroMapper-CameraMovement/UserInterface/BookmarkMenuUI.cs)・[BookmarkCommandEditor](../ChroMapper-CameraMovement/UserInterface/BookmarkCommandEditor.cs)が編集、[BookmarkRangeControlsView](../ChroMapper-CameraMovement/UserInterface/BookmarkRangeControlsView.cs)がBefore/After部品の表示、[BookmarkController](../ChroMapper-CameraMovement/Controller/BookmarkController.cs)・[BookmarkMoveAction](../ChroMapper-CameraMovement/Controller/BookmarkMoveAction.cs)が変更・Undo/Redo、[BookmarkHostAccess](../ChroMapper-CameraMovement/Controller/BookmarkHostAccess.cs)がControllerからのホスト反射API呼出 | [BookmarkNative](../tests/BookmarkNative/)：移動・対象保護・表示、[CommandCheckNative](../tests/CommandCheckNative/)：draft検証、InputNative：shortcut dispatch |
| コマンドpreview | [ScriptMapperCommandCheck](../ChroMapper-CameraMovement/Util/ScriptMapperCommandCheck.cs)がdraftの生成検証、[CommandCheckSession](../ChroMapper-CameraMovement/Util/CommandCheckSession.cs)が検査要求・取消・結果配信、[CommandMiniPreview](../ChroMapper-CameraMovement/Component/CommandMiniPreview.cs)が専用描画、[EasingPicker](../ChroMapper-CameraMovement/UserInterface/EasingPicker.cs)が曲線選択 | CommandCheckNative：範囲・Easing・描画・本体カメラとの独立・深い循環グラフ・v2/v3/v4 |
| ScriptMapper実行 | [ScriptMapperController](../ChroMapper-CameraMovement/Controller/ScriptMapperController.cs)が生成・取消・保存・Python process寿命、[ScriptMapperInput](../ChroMapper-CameraMovement/Util/ScriptMapperInput.cs)が入力snapshot、[ScriptMapperSerializationCopy](../ChroMapper-CameraMovement/Util/ScriptMapperSerializationCopy.cs)がホスト譜面のコピー、[ScriptMapperInputProjection](../ChroMapper-CameraMovement/Util/ScriptMapperInputProjection.cs)が生成用入力の投影、[ScriptMapperFileWatcher](../ChroMapper-CameraMovement/Util/ScriptMapperFileWatcher.cs)が変更監視 | [ScriptMapperRuntime](../tests/ScriptMapperRuntime/README.md)：stubで実行制御・専用WinExe子processで終了/取消、[ScriptMapperInputs](../tests/ScriptMapperInputs/)：ホスト譜面・投影・watcher。Python互換は別Core側の回帰検査も必要 |
| カメラ操作・Spline | [Default](../ChroMapper-CameraMovement/Component/DefaultCameraController.cs)・[Plus](../ChroMapper-CameraMovement/Component/PlusCameraController.cs)・[Orbit](../ChroMapper-CameraMovement/Component/OrbitCameraController.cs)が操作、[SplineEditor](../ChroMapper-CameraMovement/Component/SplineEditor.cs)が制御点編集、[CameraControlMenuUI](../ChroMapper-CameraMovement/UserInterface/CameraControlMenuUI.cs)が操作画面 | InputNative：3モードの入力・切替、Copy/Paste、Spline出力。フレームを跨ぐSpline資源解放・開始/終了は専用deferred検査。CommandCheckNative：再生計算・preview保存。統括の入力準備はInitializePluginInputActions、Reload要求はRequestModelLoads、時刻更新はUpdatePlaybackAtCurrentTime。B19で部分初期化終了・再入場を隔離検査。実機のシーン切替はユーザー確認 |
| Avatar・Recorder・外部連携 | [VRMAvatarController](../ChroMapper-CameraMovement/Controller/VRMAvatarController.cs)、[MovementPlayerController](../ChroMapper-CameraMovement/Controller/MovementPlayerController.cs)、[NalulunaAvatarsEventController](../ChroMapper-CameraMovement/Component/NalulunaAvatarsEventController.cs)、[OscController](../ChroMapper-CameraMovement/Controller/OscController.cs)、[WindowController](../ChroMapper-CameraMovement/Controller/WindowController.cs)が読込・再生・イベント・OSC・Win32を担当 | CommandCheckNative：Avatar pose。InputNativeのdeferred検査：VRM/通常model読込、Recorder binary再生、Avatarイベント、Shader資源、Window/Displayの代替境界。通常InputNative：Recorder UI・複数画面UI。実モデル描画/実モニターは未確認。OSCはloopback UDPで25項目・Update頻度9項目を確認済み（[OSC境界](OscBoundary.md)）。シーン寿命はB19の所有token/SceneResourceScopeと専用検査。実機表示は未確認 |
| カメラpackage出力 | [PackageExportMenuUI](../ChroMapper-CameraMovement/UserInterface/PackageExportMenuUI.cs)が入力、[PackageExportController](../ChroMapper-CameraMovement/Controller/PackageExportController.cs)が要求検証・BeatSaver応答を担当。[PackageExportNaming](../ChroMapper-CameraMovement/Controller/PackageExportNaming.cs)が命名、[PackageExportPlan](../ChroMapper-CameraMovement/Controller/PackageExportPlan.cs)がJSON変換、[PackageExportWriter](../ChroMapper-CameraMovement/Controller/PackageExportWriter.cs)が一時出力からの確定を担当 | deferred PackageExportChecks：85項目（3形式・BOM・source不変・失敗・lock・名前・数値・応答解析）。InputNative：UI14項目（選択path・取消・close・古いhash結果・明示Dispose）。実HTTP/ファイルdialog操作は未確認。プラグインDLLの配布packageとは別機能 |

## B02で分けた設定の境界

[Options](../ChroMapper-CameraMovement/Configuration/Options.cs)、[MovementPlayerOptions](../ChroMapper-CameraMovement/Configuration/MovementPlayerOptions.cs)、[InputSettings](../ChroMapper-CameraMovement/Configuration/InputSettings.cs)は値と既定値を持ち、従来の読込・保存入口を維持しています。
ファイルI/OとJSON変換は同じdirectoryの[OptionsPersistence](../ChroMapper-CameraMovement/Configuration/OptionsPersistence.cs)、[MovementPlayerOptionsPersistence](../ChroMapper-CameraMovement/Configuration/MovementPlayerOptionsPersistence.cs)、[InputSettingsPersistence](../ChroMapper-CameraMovement/Configuration/InputSettingsPersistence.cs)へ委譲しています。
InputSettingsのCopy・Validate・Applyはモデル側です。失敗方針の違いを共通化の名目で揃えないでください。

| 設定 | 読込時の既存契約 | 保存時の既存契約 |
| --- | --- | --- |
| Options | 欠損は既定値。個別fieldの変換失敗はログを出してそのfieldだけ継続。ファイル読取・JSON解析例外は伝播 | 全fieldを文字列として通常上書き。親directoryを作らず、例外は伝播 |
| MovementPlayerOptions | 欠損は既定値。個別fieldの失敗で設定全体を既定値へ戻し、後続fieldの処理を続行。読取・JSON解析例外は伝播 | 親directory作成 → 全fieldの文字列化 → 通常上書き。文字列化失敗でもdirectoryは残る。曲の保存先の評価位置と例外伝播を維持 |
| InputSettings | 旧Options/既定キーを起点に個別設定を反映。不正項目はfallbackとwarning、全体の例外はwarningとそこまでの結果を返す | Validate後に同じdirectoryのtempへ書き、既存fileはReplaceと`.bak`、新規fileはMove。失敗はfalse/error、tempの削除を試行 |

Options系2種は反射のfield列挙順・実行型・現在culture・JSON文字列形式を保持しています。並べ替えや数値型への変更は単なる移動とは別の仕様変更です。
InputSettings.Applyは **draftのCopy → Save → current交換 → Reapply → UIRefresh** の順です。保存失敗ではcurrent・キー・labelsを変更せず、LoadWarningも更新しません。
保存成功後のReapply/UIRefresh例外にrollbackはありません。InputSettingsの置換はファイル単位で、設定・入力・画面をまとめたtransactionではありません。
path付きinternal Applyは隔離検査用の入口です。従来入口はFilePathを渡し、この評価はCopyより前になります。
設定の特性化検査はCommandCheckNativeの[Options](../tests/CommandCheckNative/OptionsPersistenceChecks.cs)・[Movement](../tests/CommandCheckNative/MovementOptionsPersistenceChecks.cs)、InputNativeの[Persistence](../tests/InputNative/InputSettingsPersistenceChecks.cs)・[Apply](../tests/InputNative/InputSettingsApplyChecks.cs)にあります。実設定ではなく一時領域を使います。

## ファイル追加・移動時に確認する接続

- [旧csproj](../ChroMapper-CameraMovement/ChroMapper-CameraMovement.csproj)はCompileを明示列挙します。追加・移動・削除と同じ差分で追従します。
- [SDK Release.csproj](../build/Release.csproj)は製品ソースをglobで含めます。対象範囲、参照、埋込resourceのLogicalNameも確認します。
- [ScriptMapperRuntime.csproj](../tests/ScriptMapperRuntime/ScriptMapperRuntime.csproj)と[ScriptMapperInputs.csproj](../tests/ScriptMapperInputs/ScriptMapperInputs.csproj)は一部製品ソースを直接Compileします。移動時は製品だけでなくテストのリンク先も追従します。
- ScriptMapper.Coreは別リポジトリへのProjectReferenceです。ホストManaged DLL、[同梱DLL](../ChroMapper-CameraMovement/DLL/)、shader資産の更新を自作ソースの責務分離へ混ぜません。resource名・JSON名・Unity/反射から参照される入口も互換境界です。

## 検証と結果の読み方

現在のビルド・package・隔離Unityの再現コマンドは[検証案内](../tests/README.md)を参照します。過去の手順と結果は[RefactoringProgress](RefactoringProgress.md)へ時系列で保持しています。
製品buildだけでテスト実行済みとは扱わず、変更箇所に対応する検査を選びます。主要5プロジェクトと結合DLL用PackageNativeは製品slnの外にあります。
通常の自動検証は配置を無効にし、旧形式とSDKの依存DLLを揃えて実施します。両csprojはLangVersion=latestを明記済み。旧→SDK Rebuildの順でCore出力も揃えます。
隔離Unityの入力・描画、stubの制御検査、PackageNativeによる結合DLLロードは、それぞれの証拠を分けます。結合DLL全型が読み込めても、実ChroMapperのUI・URP・他プラグインとの共存確認とは扱いません。
実アプリの起動・操作、DLL配置、push・公開は自動検証から独立した作業です。実施していない確認は未確認のまま明記します。

## 起動・所有・終了の境界（B19）

[Plugin](../ChroMapper-CameraMovement/Plugin.cs)は有効なPlugin instanceとeditor scene handleを所有し、EnterEditor/CloseEditorとsceneUnloadedで接続を管理します。重複入場を無視し、古いinstanceが新しいruntimeを止めないようにします。

[CameraMovementController](../ChroMapper-CameraMovement/Component/CameraMovementController.cs)はBeginRuntime → RunInitialization/InitializeScene → Update → ShutdownPluginRuntimeStateの順を管理します。初期化中のReloadは成功後へ保留し、失敗時は所有資源を片付けます。通常の機能OFFとscene/Plugin終了は、再利用する入力・資源の扱いが異なります。

[SceneResourceScope](../ChroMapper-CameraMovement/Util/SceneResourceScope.cs)は生成UnityObject、解除callback、本体へ一時適用した値を管理します。共有font/Shaderや他pluginのcameraは破棄しません。値の復元は最後の自分の書込値と一致する場合だけです。

[CameraModelLoader](../ChroMapper-CameraMovement/Controller/CameraModelLoader.cs)はAvatar/Saber/VRM/Recorder要求を調整し、[AssetModelLoadOperation](../ChroMapper-CameraMovement/Util/AssetModelLoadOperation.cs)はnative bundleと読込済objectの所有を転送します。停止したcoroutineにだけcleanupを依存させず、遅延callbackも自分の要求tokenとownerを確認します。

[UI](../ChroMapper-CameraMovement/UserInterface/UI.cs)のShutdownMenusはroot群をまとめて閉じ、入力lease・Command Check・Spline・Move・package hash要求を終了します。UI.Disposeはアイコンとボタン登録も解放します。[PanelLifetime](../ChroMapper-CameraMovement/UserInterface/PanelLifetime.cs)はパネルのdisable/destroyを専用要求の取消へ接続します。

## 今後のCodex作業で守る点

- public facade、Unityメッセージ、JSON名、入力action名を変更する前に利用箇所を確認。新たな公開API変更や座標仕様の統一を機械的抽出へ混ぜない。
- async/coroutine追加時は「開始時の入力を捕捉」「旧tokenの結果を拒否」「成功した資源の所有を転送」「失敗/取消/破棄を同じ境界で片付ける」を設計する。
- MainMenuUI/SettingMenuUI等の単純な値とcallbackの配線は維持。新しい責務を増やす際に専用helperへ分け、見た目だけの共通化で保存順・culture・設定反映時期を変えない。
- ファイル追加は旧Compile登録と必要なtestリンクを同時更新。最新の両ビルドを揃え、[再実行スクリプト](../tools/RunRefactoringChecks.ps1)で関連検査を行う。packageだけの検査には[CheckPackage](../tools/CheckPackage.ps1)とPackageNativeを使う。
- [最終確認と残件](RefactoringReview.md)に残した互換上の差・外部来歴・実機未確認を、未記録のまま解消済みにしない。

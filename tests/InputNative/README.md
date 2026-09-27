# 入力設定の隔離Unity検証

対象ChroMapperのMain.dll、Input.dll、Unity.InputSystem.dllを参照するnet48実行ファイルです。
UnityのネイティブAPIを使うため、通常の.NETプロセスで直接実行せず、隔離したUnityプロジェクトで実行します。

検証内容:

- 旧Optionsからの移行、設定の保存・再読込・バックアップ、未割当、不正な項目、重複、保存失敗。
- 本体のコールバック登録に対するHarmony制御。継承したジェネリック型のコールバック、同一グループ内のUndoとRedoの区別、他の所有者のロック、canceled通知、保存、カメラ操作中の再生。
- 仮想キーボード・マウスから実際のInputActionへ入力。修飾キー、押しっぱなし、即時再割当と解除。
- 設定パネル35項目、キー・マウスの割当待ち、Esc取消、下書きの分離、個別停止チェック、クローズ時の解除、合成UIによる描画。
- ブックマーク4キーが既存ボタンと同じ操作入口・選択番号に到達すること。操作入口だけをspyに置換し、破壊操作は実行しません。非表示、未選択、文字入力、割当待ちでは実行されないこと。

## 実行手順

1. 製品のbuild/Release.csprojをReleaseでビルドします。ChroMapperDirを指定し、DeployToChroMapper=falseを付けてください。
2. このInputNative.csprojをReleaseでビルドします。HostはChroMapper_Data/Managedへのパスです。
3. Unity 2021.3.45f2で空の隔離プロジェクトを用意します。Packages/manifest.jsonのdependenciesは空にします。
4. そのAssets/Pluginsへ対象ChroMapperのInput.dll、Unity.InputSystem.dll、UnityEngine.UI.dll、Unity.TextMeshPro.dllをコピーします。本体インストール先には書き込みません。
5. ChroMapperソースのAssets/TextMesh Pro/Resources/Shadersを隔離プロジェクトのAssetsへコピーします。日本語フォントをAssets/TestFont.ttcとしてインポートします（Windowsならローカルのmeiryo.ttcなど）。フォントはリポジトリへ含めません。
6. UnityRunner.cs.txtをAssets/Editor/InputValidation.csとしてコピーします。
7. Unityを-batchmode -force-d3d11 -executeMethod InputValidation.Runで起動し、-projectPath、-cameraRepo、-cameraHost、-cameraOutputを指定します。-cameraRepoはCameraMovementリポジトリ、-cameraHostは本体Managedフォルダ、-cameraOutputは検証専用の出力フォルダです。

RunnerはPlay Modeに入ってから実行します。編集モードだけではInputSystemの初期化や遅延Destroyの前提が異なるため、InputNativeには-cameraEditModeを付けないでください。
入力はInputState.Changeで仮想デバイスへ与えます。OSへのキー送信や、実行用ChroMapperの起動・操作は行いません。

結果は-cameraOutput配下のvalidation-InputNative/console.txt、result.txt、exit.txtへ出力します。
keybind-panel.pngとmapping-panel.pngは、実際のパネル生成コードと合成した本体部品で描画した画像です。実アプリのスクリーンショットとは区別してください。
keybind-details.pngとmapping-details.pngでは、クリックして開いた行内の詳細も確認できます。
UI内部の例外も検査対象です。設定保存には検証専用ファイルを使います。

同じRunnerで-cameraTest BookmarkNativeを指定すると既存のブックマーク検証を実行できます。
CommandCheckNativeは編集モードの即時破棄を前提とする検証を含むため、-cameraTest CommandCheckNative -cameraEditModeで実行します。
既存の各検証プロジェクトは先にReleaseでビルドしてください。

これは本体DLLを用いた隔離検証です。実ChroMapperでのキーの押し順、IME、ウィンドウの拡大縮小、他プラグインとの併用を保証するものではありません。

## 2026-09-23の検証結果

Releaseビルドは警告0・エラー0で成功し、ILRepackによる配布用DLLの生成も成功しました。
InputNativeは98項目、BookmarkNativeは29項目、CommandCheckNativeは30,989項目を通過しました。
新しいパネルの描画画像を確認し、検証中のUI例外検査も通過しています。

本体のPlayer向けInputSystem.dllをUnity Editorに読み込んでいるため、Play Modeへの移行時に「Unrecognized InputUpdateType: Editor」のログが出ました。
このPlayer版DLLとEditorの組合せでは、移行時だけでなくframe更新中にも同種ログが出ます。Play Mode内の入力・コールバック・UI検証のassert成功とは区別してください。
実行用ChroMapperへの配置と実アプリ操作は、この検証に含めていません。

## 2026-09-24のUI表記調整

追加したUIの説明・状態・エラーを短い英語へ統一し、設定パネルのマウスオーバー表示を行内の詳細表示へ変更しました。
当時はブックマークの4キーをパネル下段に常時表示していました。この表示は以下のB21-1で取り消しています。
Releaseビルドは警告0・エラー0、InputNativeは106項目、CommandCheckNativeは30,991項目を通過しました。
行の展開・折りたたみ、行の重なり、スクロール位置維持、継承されたポップアップの除去、ブックマークのキー表示と配置を検証しています。
通常表示と詳細表示の4画像も確認しました。実アプリでの表示・操作は未確認です。

## ブックマーク操作パネルの復元（B21-1）

2026-09-27のユーザー確認で、キーバインド機能追加前の76cb7b3を操作パネルの見た目の基準に戻しました。
750×55の高さと既存ボタン・入力欄の配置を維持し、追加したキー一覧は取り除きます。キー確認はMore Settings → CameraMovement KeybindsのBookmarks項目です。
CommandCheckNativeは実UIの寸法・キー一覧がないこと・操作欄の収まりを検査します。InputSettingsApplyChecksは削除済みラベルの代わりに、既存ボタン表示と実InputActionの再割当・保存失敗時の非反映を引き続き検査します。
Before/Afterを含む編集画面の機能は継続します。[検証結果](../../docs/refactoring/B21-1-Result.json)を参照してください。

## AssetBundle寿命の検証（B19-10）

AssetBundleLifetimeChecksは制御callbackだけでなく、実際のPrefab Bundleを読み込みます。通常転送、途中取消、asset欠損、受取側例外、受取先なしの14項目が対象です。描画資産の互換性や実Avatarの確認は含みません。

1. 検査用の空Unity 2021.3.16f1 projectを別に用意し、AssetBundleFixture.cs.txtをそのAssets/Editor/AssetBundleFixture.csへコピーします。
2. Unityを `-batchmode -quit -nographics -projectPath <fixtureProject> -executeMethod AssetBundleFixture.Build -cameraAssetBundleOutput <blockOutput>/fixtures-compatible` で実行します。生成物は検査専用directoryへ置きます。
3. 通常の隔離Unity 2021.3.45f2 projectで `-cameraTest InputNative -cameraDeferredType AssetBundleLifetimeChecks -cameraOutput <blockOutput>/<phase>` を指定します。testは `<blockOutput>/fixtures-compatible/ownedmodels` を使用します。

この環境では2021.3.45f2で生成した同種Bundleを同EditorでFile/Memory両経路から読むと互換性エラーになりました。version文字列を除外して再生成しても同じ結果でした。原因は未確定です。2021.3.16f1で生成したfixtureは2021.3.45f2で正常に読めることを検査の先頭でも確認します。この差は製品の読込不具合とは区別します。

B19-10のログは `artifacts/refactoring/B19-10-20260927/` の `fixtures`、`fixtures-stripped`、`fixtures-compatible`、`native-reproduce`、`after` にあります。初期2回の失敗はfixture前提の不成立、native-reproduceは実際の途中取消によるBundle残留です。Player向けInputSystemをEditorで使う既知ログは引き続き別記します。

全系統・追加deferred検査と結合DLLの再現手順は [検証案内](../README.md) を参照してください。

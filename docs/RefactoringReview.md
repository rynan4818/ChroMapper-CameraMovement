# リファクタリング最終確認と残件

2026-09-27。承認済み計画B00～B20のソース点検・小ブロックごとの修正・自動検証・ローカルコミットを実施しました。**実ChroMapperの必要なユーザー確認は未完了**です。計画全体の実機確認込みの完了とは区別します。

対象は `D:/PROGRAM/C#/ScriptMapper/ChroMapper-CameraMovement`、ブランチは `refactor/cameramovement-incremental`。B20終了時まではDLL未配置でした。その後ユーザー指示で075f7bbのDLLを配置し、実機指摘に対してB21-1を実施しました。サブエージェント・push・merge・reset・実ChroMapper起動は行っていません。Core・ChroMapper本体・Python版のソースも変更していません。

## 現在の入口

| 用途 | 一次資料 |
| --- | --- |
| 次の機能追加・修正 | [開発案内](DevelopmentGuide.md) |
| 全ファイルの判断と証拠 | [RefactoringCoverage.csv](RefactoringCoverage.csv) |
| 各変更の理由と検証 | [実施記録](RefactoringProgress.md)、[ブロック結果](refactoring/) |
| 再現可能なビルド・検査 | [tests/README.md](../tests/README.md) |
| 配布物の依存・来歴 | [Third-party notices](../THIRD-PARTY-NOTICES.md) |
| 再開時の制約と手順 | [RefactoringResume.md](RefactoringResume.md) |

対象一覧は行数を増やすことを目的にせず、既存コード・外部資産・検査・文書を「整理済み」「確認の結果、現状維持」「外部・生成物として確認済み」に分けます。「維持」は未読を意味しません。静的確認と自動検査はStatus/Noteで区別します。

## 実機指摘への追加対応（B21-1）

ブックマーク操作パネルの基準を、ユーザー指定のキーバインド機能追加前76cb7b3へ修正しました。キー一覧を取り除き、高さ84から55へ復元。既存27箇所の配置・寸法・文字設定が一致します。キーバインドとBefore/Afterは維持し、他UIの製品ソース変更はありません。
更新した検査は修正前に寸法不一致を検出し、修正後はCommand 31,399 / Input 777 / Bookmark 73 / UI lifetime 10 / PackageNative 19項目が成功。[検証結果](refactoring/B21-1-Result.json)参照。
修正版packageは `artifacts/refactoring/B21-1-20260927/package.zip`。7fcbf6fのDLLを配置・SHA256照合後、2026-09-27にユーザーから「問題有りません」と報告され、ブックマーク操作パネル復元の実機確認は完了しました。配置記録は同directoryのdeployment.jsonです。他領域の個別確認結果はこの報告から推定しません。

## B20終了時の自動検証

- B20-3で旧ReleaseとSDK Releaseを再ビルドし、主要5系統・追加21系統・PackageNativeを直列実行。件数と再実行コマンドはtests/README、実結果はB20-3-Result.json。
- 旧csprojはLangVersion上書き不要。すべて配置無効。SDK packageはCoreと8 DLLをILRepackで結合し、ZIPに本体DLL・README・本体LICENSE・第三者表示・6ライセンス本文の計10ファイル。
- B00の公開/継承向け署名1,104件は欠落0。現在1,106件。両ビルドの署名とassembly referencesが一致。完全な属性・serialization契約の証明ではなく、個別回帰検査も併用する。
- 結合DLLは隔離Unityで全1,040型をロードし19項目成功。製品3資源の名前/内容、Coreの埋込データ、外部依存として残らないことも照合。[メタデータ](refactoring/B20-3-Package.json)参照。
- 8外部DLL・3埋込資産はB00からhash不変。B20終了時の実配置DLLのSHA256は `3615FDE95A99470E8E58A6A2533403F55ECD716A411C44EF783923B92DFB6DFD` だった。現在の配置状況はB21-1の記録を参照。
- Coreソースは不変。B07のRegression 285,447 assert / 162 Python golden fixturesおよびSnapshotRegression smokeを既存証拠として保持。今回B20ではPython corpusを再生成していない。

B20終了時のpackageは `artifacts/refactoring/B20-2-20260927/package.zip`。B20-3/4は検証ツール・文書の変更で、B21-1でブックマークUIを修正しました。バージョンは1.14.1.4を維持し、リリースは作っていません。詳細ログとZIPはGit対象外のローカル成果物です。

## 意図的に維持した境界

- public facade、staticな設定/UI参照、Unityメッセージ名、反射対象、JSON名、public ValueTupleの型は互換性のため保持。所有・生成・取消・終了の内側を分けた。
- Options / MovementPlayerOptions / InputSettingsは欠損・不正値・保存失敗の契約が異なる。見た目の重複を理由に統合しない。
- Camera Copyは現在culture、Pasteはinvariant。Pasteのorigin補正、通常Avatarのorigin代入とVRMの加算の違い等、既存の座標契約は特性化検査で維持。仕様統一は別変更。
- MainMenuUI / SettingMenuUIの設定配線はそのまま。接続先の所有やshutdownを整理し、Spring Boneの未読込例外は独立修正。NJSなど明示的なユーザー設定はscene終了時の一時状態復元と混同しない。
- UIテンプレート・共有TMPフォント/Shaderは借用。生成したMaterial、RenderTexture、パネル、モデル、専用camera等を所有側で解放する。終了時のUnity破棄はframe終端になる。
- ScriptMapperは同時workerを1つに制限する。Shutdownで取消後、完了したtask/CTSの参照が次回Tickまで最大1組残る場合がある。旧結果の反映を防ぎ、再入場で回収する。参照を即消して新workerを並行開始する変更はしない。
- SceneResourceScopeの本体値復元は「現在値＝自分の最後の書込値」の場合だけ行う。同じ値を他者が後から書いたことまでは判別できない。
- 外部由来のOSC encoder / BlendShape等は元表示を保持。DebugTimer/TimeoutTimerはinternalで静的呼出を検出しなかったが、反射利用の不存在は断定せず残す。新規処理へ無検証で転用しない。

## 実機確認待ち

ユーザーが担当します。DLL配置は明示的に許可されました。修正版は検証と停止確認・バックアップ・SHA256照合を経て配置し、ChroMapperの起動・終了・実操作はユーザーが行います。

| まとまり | 確認する内容 |
| --- | --- |
| 入力・編集 | Keybinds/Mapping Disable、F9/F10/F12/Insert、IME、フォーカス、割当待ち、他プラグインとの共存、Before/AfterとRestart、MoveのUndo/Redo |
| カメラ・シーン | Default/Plus/Orbit、main/sub/layout、Spline、再生/巻戻し、previewの独立、有効無効・譜面再入場・難易度切替 |
| Avatar・Recorder | 実avatar/VRMの材質と表示、未読込時設定、遅延読込中の終了/再入場、Recorder/Saber、Naluluna表情 |
| 外部連携・出力 | 実モニター・Win32、OSC受信側、BeatSaver HTTP、ファイルdialog、camera packageの外部ツール再読込 |
| 描画 | 実URP renderer/overlay stack、Bookmark前面描画、ミニプレビュー、DPI/画面倍率 |

## 検証環境と来歴の限界

隔離EditorにホストPlayer版InputSystemを読み込むとEditor update-typeエラーが記録される。assert結果と別記し、隠していない。Unity 2021.3.45f2生成のPrefab fixtureが読めなかった問題は原因未確定で、2021.3.16f1生成fixtureで所有/取消を検査した。実製品bundleは再生成していない。

旧取り込み元の正確なrevisionやアイコン原本の来歴には未記録部分がある。第三者表示へ明記し、依存DLL更新・Shader再生成・公開の判断へ持ち越す。これらと実機確認は、静的整理や自動検査だけで解決済みにしない。

ChroMapper-CameraMovement 1.14.1.5

今回の変更
- ブックマークUIの初期X位置を100に変更。
- 任意コマンドをドロップダウンへ統合し、stopを先頭・初期選択に設定。
- ＋を一覧の左側、Moveを下段右端に配置し、現在の内容表示と入力欄を拡張。
- More SettingsにQuick Commandsを追加し、コマンド一覧の変更・追加・削除に対応。
- ブックマーク入力用のEaseと、プレビューのDel&Paste・初期全選択を追加。
- More Settingsのボタン配置と、設定画面にブックマークUIが重なる問題を修正。

インストール
ChroMapperを終了してから、Plugins/ChroMapper-CameraMovement.dllを
ChroMapperのPluginsフォルダーへコピーしてください。
設定ファイルや譜面ファイルはこのZIPに含みません。

ScriptMapperはC#版が標準です。ScriptMapper.CoreはDLLに含まれるため、
通常の利用にscriptmapper.exeは不要です。
従来のPython版を選ぶ場合のみ、別途scriptmapper.exeを用意してください。
操作・設定:
https://github.com/rynan4818/ChroMapper-CameraMovement
https://github.com/rynan4818/ChroMapper-CameraMovement/blob/main/docs/ScriptMapper統合.md

同梱物
- Plugins/ChroMapper-CameraMovement.dll
- README.txt
- LICENSE（本体のMIT License）
- THIRD-PARTY-NOTICES.md
- licenses/（取り込み元のライセンス本文）

結合DLLにはScriptMapper.CoreとUniVRM由来の8 DLLをILRepackで含めています。
UniVRMの元版は既存記録でUniVRM-0.96.2_b978.unitypackageです。
vrmavatar.shaders、commandpreview.shaders、Icon.pngは埋込資源です。
依存物の由来・著作権・確認できていない来歴はTHIRD-PARTY-NOTICES.mdを参照してください。

このリファクタリング版の実ChroMapperでの操作・モデル描画・複数画面・
他プラグインとの共存確認は別途必要です。自動検査の成功だけで実機確認済みとは扱いません。

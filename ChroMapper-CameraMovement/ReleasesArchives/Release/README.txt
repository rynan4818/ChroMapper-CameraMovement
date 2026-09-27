ChroMapper-CameraMovement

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

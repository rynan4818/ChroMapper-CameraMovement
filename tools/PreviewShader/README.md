# ミニプレビュー用シェーダー

`ChroMapper-CameraMovement/ShaderSources/CommandPreviewOpaque.shader` は、完成したカメラ映像のRGBをそのままUIへ表示する。カメラが出力したアルファだけを無視し、CanvasGroupのフェード、UIの色、RectMask2D・ステンシルのマスクを保持する。

一部の `.avatar` のBeatSaber/Unlit Glowシェーダーは色を描画してもアルファを0にする。その映像を標準RawImageで表示するとパネルの灰色が透けるため、専用表示を使用する。アバターのマテリアル、髪や衣装の透過計算、カメラの軌跡は変更しない。

通常の.NETビルドでは同梱済み `Resources/commandpreview.shaders` を埋め込む。B20では資産のhashをB00と比較し、既存bundleを再生成していない。シェーダーを修正した場合だけ、Unity 2021.3の隔離プロジェクトでバンドルを再生成する。

1. `Editor/PreviewShaderBuild.cs` を隔離Unityプロジェクトの `Assets/Editor` にコピーする。
2. Unityを `-batchmode -quit -projectPath <隔離プロジェクト> -executeMethod PreviewShaderBuild.Build -previewShaderSource <CommandPreviewOpaque.shaderの絶対パス> -previewShaderOutput <出力フォルダー>` で実行する。
3. 出力バンドルをまず隔離環境でLoadFromFileとShader.Find/描画検査に通し、target hostとのUnity版・graphics APIを照合する。成功後に製品の `Resources` へコピーし、埋込名と内容hashを確認してビルドする。実ChroMapperへのDLL配置・表示確認は別作業。

B19の別用途prefab fixtureでは、隔離Editor 2021.3.45f2で生成したbundleを同じEditorが読み込めず、2021.3.16f1生成で検査できた。原因は未特定であり、全shader bundleに同じ問題があるとは断定しない。生成成功だけでロード互換を判定せず、失敗時のEditor版・ログ・bundle hashを残す。

バンドルは現在のWindows版ChroMapper用（Direct3D 11/12）。`.manifest` は製品への同梱不要。検証は `tests/CommandCheckNative` の画素比較で、出力アルファ0～1、CanvasGroupのフェード、RectMask2D、画面を閉じた際の破棄を確認する。

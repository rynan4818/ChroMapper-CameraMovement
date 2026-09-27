# Third-party notices

ChroMapper-CameraMovement本体は[MIT License](LICENSE)です。結合DLLに含む外部ライブラリ・取り込み元の表示を以下へまとめます。ライセンス本文はZIPの `licenses` に同梱します。取り込み済みソース内の著作権表示も保持します。

| 対象 | 使用箇所・由来 | 同梱する本文 |
| --- | --- | --- |
| UniVRM / MToon | READMEの記録ではUniVRM-0.96.2_b978.unitypackage。8 DLLとvrmavatar.shaders | [UniVRM v0.96.2](licenses/UniVRM-v0.96.2.txt) |
| ScriptMapper.Core | 隣接ScriptMapperCSharpのProjectReferenceをILRepackで結合 | [ScriptMapper.Core](licenses/ScriptMapper.Core.txt) |
| CameraPlus | CameraPlusディレクトリのカメラスクリプト処理を取り込み・改修 | [CameraPlus](licenses/CameraPlus.txt) |
| ChroMapper-Lolighter | UI生成処理の取り込み元 | [Lolighter](licenses/Lolighter.txt) |
| VirtualMotionCapture | BlendShape処理の参考・取り込み元 | [VirtualMotionCapture](licenses/VirtualMotionCapture.txt) |
| OscJack | OscClient / OscPacketEncoder / OscDataTypes | [OscJack](licenses/OscJack.txt) |

本文の取得元（2026-09-27）:

- [UniVRM v0.96.2 LICENSE.txt](https://github.com/vrm-c/UniVRM/blob/v0.96.2/LICENSE.txt)
- [CameraPlus LICENSE](https://github.com/Snow1226/CameraPlus/blob/master/LICENSE)
- [Lolighter LICENSE](https://github.com/KivalEvan/ChroMapper-Lolighter/blob/main/LICENSE)
- [VirtualMotionCapture LICENSE](https://github.com/sh-akira/VirtualMotionCapture/blob/master/LICENSE)
- [OscJack LICENSE](https://github.com/keijiro/OscJack/blob/master/LICENSE)
- ScriptMapper.Core: 隣接ScriptMapperCSharpのLICENSE、commit `9e15ab3509d3793f4cac7fb5757ae2b389244875`。

CameraPlus / Lolighter / VirtualMotionCapture / OscJackの当初の取り込みcommitは記録されていません。同梱本文は上記取得元の内容であり、過去の正確な取り込みrevisionを特定できたという意味ではありません。UniVRMの版は既存READMEの記録によります。DLLのAssemblyVersionだけから元unitypackageの完全な再現性は確認できません。

アイコンは既存READMEでICONIONおよびGoogle FontsのMonochrome Photosが出典として記録されています（[ICONION](http://iconion.com/ja/)、[Google Fonts](https://fonts.google.com/icons?selected=Material+Icons:monochrome_photos:)）。元の編集ファイル・取得revision・当時の権利表示は未保存です。今回Icon.pngは変更していません。この記録は来歴の限界を明示するもので、画像に新たなライセンスを付与しません。

ChroMapper / Unity / InputSystem / Harmony / Newtonsoft.Json等のホストDLLはビルド参照で、配布ZIPへ複製しません。ILRepackはビルドツールです。

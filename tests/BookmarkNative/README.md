# BookmarkNative

実際のChroMapper Main.dll、UnityのGameObject/TMP、ビルド済みプラグインを使う検証です。単独の.NETプロセスでは実行できません。

1. `build/Release.csproj`をReleaseでビルドする。
2. このプロジェクトをReleaseでビルドする。別のChroMapperを使う場合は`-p:Host=<ChroMapper_Data/Managed>`を指定する。
3. 隔離Unity 2021.3プロジェクトのEditorスクリプトから、ホストManagedフォルダーとプラグインbuild/bin/Release/net48をAssemblyResolveの探索先に指定する。
4. BookmarkNative.exeをAssembly.LoadFromで読み込み、EntryPoint.Invoke(null, new object[] { new string[0] })を呼び出す。戻り値0、`PASS bookmark native checks=73`が成功条件。

入力譜面はメモリ上で作成します。元の譜面やユーザー設定は保存しません。空のシーンで実行してください。

検証対象: 不正な数値4種、移動後の並び順とデータ参照、120→240 BPMの変換、タイムライン位置、名前・色の保持、Undo/Redoと変更イベント、同一BEATの順序とその復元、削除済み対象・別難易度への干渉防止、TMPの強調・切替・解除。

2026-09-20: Unity 2021.3.45f2 + インストール済みChroMapper Main.dllで29項目成功。Undo/Redoのアクション本体を呼んでおり、キーボード操作やUIの見た目の確認とは別です。

カーソル移動は本体の時刻値を設定して検証します。追加対象: 表示だけの追従、点滅の明暗、Cancelの位置と透明度復元、別ブックマークを越えた対象固定、通常選択への復帰、難易度変更・メニュー終了時の取消。
2026-09-26（B05）: 73項目成功。追加44項目はpublic MoveBookmark→実ホストAddAction/instance Undo/Redo、履歴通知とmap保護、後から追加した同時刻対象、実TMPラベル生成・再利用・削除、表示範囲境界、scale通知とOnDestroy解除を検査する。試験用history/map/event/optionsを復元し、本体の履歴処理は抑止しない。

ラベル検査はinactive親の文字列・位置・activeSelf・cache状態であり、実描画の品質は未確認。PlayModeのDestroyがフレーム末尾で完了することは同期検査に含めない。Overlayの初回生成にはURP rendererとBackground sorting layerが必要で、現在の隔離projectでは未実行。詳細と再現ログはdocs/RefactoringProgress.mdのB05を参照。

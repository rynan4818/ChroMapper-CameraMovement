# ブックマークUI整理・実機指摘対応（2026-10-04）

ユーザーの設計承認後にUIを整理し、実機画像での指摘に合わせた再調整の承認と、stopボタンを一覧へ統合する追加指示を反映した。
対象ブランチは `refactor/cameramovement-incremental`。配布版は1.14.1.5。実装・自動検証・DLL配置まで完了し、今回の修正版の実ChroMapper確認は未実施。

## 現在の配置と操作

- `bookmarkUIAnchoredPosX` の初期値は150から100へ変更済み。保存済みの位置は従来どおり優先する。
- ブックマークパネルの全体幅は元の750、高さ55。上段の現在ブックマーク表示欄は幅448、下段のコマンド入力欄は幅496。
- 上段は番号・現在のコマンド、`+`、任意コマンドのドロップダウン、Check、Ease、Spline。誤操作防止の追加指示に従い、`+` は一覧の左側に置く。
- 下段はCopy、Clear、入力欄、New、Change、Del、Move。MoveはDelの右端へ戻した。Setチェックボックスと独立したstopボタンは廃止。
- ドロップダウンの閉じた幅は100から64へ縮小。矢印と文字の領域を明示し、文字領域の高さを20確保。展開時は幅180以上を確保する。新しいQuick Commands編集画面の選択文字にも同じ余白修正を適用。
- stopを先頭の固定項目として追加し、パネル作成時の初期選択にする。編集可能な一覧はcenter／top／side／diagf／diagbを初期値とし、旧設定の内容を引き継ぐ。任意項目を全削除してもstopと `+` は利用できる。
- 選択したコマンドは `+` で入力欄末尾に追記。ドロップダウンを選択しただけでは入力を変更しない。一覧編集後も残っている選択項目を維持し、選択項目が削除された場合はstopへ戻す。
- ボタン間は主に3、ボタン文字の左右余白は2。入力と表示の領域を広くするために余白を詰めた。
- Easeは既存のイージング選択画面を開き、ブックマーク入力欄へ直接反映。対応する通常書式では追加・置換し、特殊書式は既存のCopy操作を使う。ポップアップ表示でブックマークパネルの保存位置や倍率を変更しない。
- Check／Changeでプレビュー画面を開くと、コマンド入力欄にフォーカスを移して全文を選択する。開いたときだけ適用し、その後の編集・再フォーカス・プレビュー更新で選択し直さない。
- Check／Changeのプレビューには、入力欄全体をクリック時のクリップボードで置き換えるDel&Pasteを右端に追加。空のクリップボードは空文字を設定する。入力変更としてプレビューを再検証し、競合時には無効化する。
- 設定画面は開くたびに前面へ移す。Keybinds／Mapping DisableからMore Settingsへ戻る際も同様。ブックマークのEaseを閉じると、ポップアップを開く前のパネル順序へ戻す。
- More Settingsは500×280。下段をScriptMapper／Keybinds／Mapping Disable／Quick Commandsの4ボタン、各108×26、等間隔に揃えた。
- Quick Commands画面は一覧から選択してAdd／Update／Removeで編集し、Saveで確定、Cancelで破棄する。保存失敗時は編集画面を維持し、メモリ内の登録リストを元に戻す。先頭の固定stopは編集対象に含めない。

## 設定の互換性

既存の `cameramovement.json` に新しい `quickCommands` 配列がなければ、旧 `quickCommand1`～`quickCommand5` の内容を順に使用する。デフォルトはcenter／top／side／diagf／diagb。新画面でSaveすると任意数の文字列配列を保存する。空配列も有効な設定で、旧項目から再補充しない。旧6番目の設定フィールドは維持する。固定stopはUIで追加するため、登録リストや保存形式を変更しない。

従来の数値・bool等の保存形式は維持。新しい配列が不正な場合は警告を出し、旧5項目を使う。コマンドに含まれる改行は保持し、ドロップダウン上の表示だけ空白に置き換える。

## 選択文字が消える問題の確認

ローカルのホストソースの `JustDropdown.prefab` では、選択文字のRectTransformに縦13の余白があり、高さ20のドロップダウンでは文字領域が高さ7になる。この余白を検証用部品へ再現し、修正前に文字が欠ける条件と、修正後にstopからdiagbまでの6項目の文字が描画されることを確認した。ホストソースは2024年時点のローカル版であり、インストール済みホストの現在のアセットを直接読んだ証拠ではない。

検証用部品は一覧内の自動文字サイズも合わせ、展開した6項目について文字メッシュと描画を確認した。入力欄もマスク付きの検証用部品を用いた。実ChroMapperのフォント・UI倍率・位置関係はユーザー確認対象。

## 検証結果

旧形式ReleaseとSDK Releaseはともに警告0、エラー0。

| 検査 | 結果 |
| --- | --- |
| CommandCheckNative | 31,455成功 |
| BookmarkNative | 73成功 |
| InputNative | 782成功 |
| UiLifetimeChecks | 10成功 |
| SplineEditingLifecycleChecks | 20成功 |
| PackageNative | 19成功、1,102型をロード |
| Package metadata | 両ビルド・結合DLL・依存型・リソースの整合性確認成功 |

旧設定の引き継ぎ、5件超の保存、空一覧、不正配列、変更・追加・削除、キャンセル、保存失敗、選択保持、stopへの復帰、コマンド追記、Easeの反映、クリップボード置換、競合時の無効化、パネルの範囲と重なりを検証した。保存検査は専用の一時ファイルを使う。

ログは `artifacts/ui-wide-20261004/`。両Releaseビルドはcheck-01、関連操作と寿命の検査はcheck-02、描画条件を補った最終CommandCheckNativeはcheck-04。check-01には展開検査のTMP初期化不足による失敗を保持し、check-03は一覧内の文字自動サイズを検証用部品へ合わせる前の描画を保持している。配布用DLLの検査はpackage-checkとpackage-native。

さらに `+` の左配置を反映し、`artifacts/ui-apply-left-20261004/check-01/` で両Releaseビルド（警告・エラー0）とCommandCheckNative 31,435項目を再確認した。同ディレクトリ群のpackage-check／package-nativeも成功。

最終描画画像は `artifacts/release-1.14.1.5-20261004/check-01/milestone/validation-CommandCheckNative/` にある。実装したUIを合成したホスト部品・検証用フォントで描画したもので、実ChroMapperのスクリーンショットではない。

## プレビュー入力欄の初期全選択

追加設計を提示してユーザーのOK後に実装。TMPの標準全選択を、Check／Changeで開いた際の初回フォーカスだけ有効にする。TMPがLateUpdateでフォーカスを確定するまで設定を維持し、確定後・選択解除時・画面終了時には通常の設定へ戻す。

実際のCheck／Changeボタン経路で、改行・日本語・サロゲートペアを含む全文の選択とコピー、貼り付け・文字入力での全置換、元ブックマークの保持、再検証・再フォーカスで選択を取り直さないこと、再表示・空欄・即時終了・入力ロック解除を確認した。検査はホストTMPと明示的に初期化したEventSystemを使う隔離Unity上の操作であり、実ChroMapperでの操作確認ではない。

`artifacts/ui-select-command-20261004/check-05/` で両Releaseが警告0・エラー0、CommandCheckNative 31,447、InputNative 777、UiLifetimeChecks 10を確認。同ディレクトリ群のpackage-check／package-nativeも成功（19項目・1,102型）。check-01～04には検証用の内部参照・EventSystem初期化の不足と、選択範囲の直接指定で貼り付け検査が失敗した過程を保持している。最終版はTMP標準の全選択を使用する。

## 設定画面の表示順

キーバインド設定の下部にブックマークパネルが重なる実機報告を受け、設計提示とOK後に修正。原因は、Easeがブックマークパネルを前面へ移したまま閉じ、設定画面の表示時に順序を更新していなかったこと。

More Settings、Keybinds、Mapping Disable、ScriptMapper Settingsは表示時に前面へ移す。Keybinds／Mapping DisableからMore Settingsへ戻るときも前面へ移す。Quick Commandsは既存の前面表示を維持。ブックマーク用Easeは開く前の親と表示順を保持し、閉じた際に一度だけ元へ戻す。プレビュー画面用Easeの表示順は従来どおり。

`artifacts/ui-panel-order-20261004/check-01/` で両Releaseが警告0・エラー0、CommandCheckNative 31,455、InputNative 782、UiLifetimeChecks 10を確認。前面に残ったブックマークパネルから各設定画面を開く場合、More Settingsへの復帰、Keybinds再表示、Easeを開いたままQuick Commandsを開く場合、Easeの終了・再表示・重複した終了処理を検証した。同ディレクトリ群のpackage-check／package-nativeも成功（19項目・1,102型）。

これらは隔離Unityでの検証。実ChroMapperでの設定画面の重なりはユーザー確認待ち。

## 配布版1.14.1.5

ユーザーの配布・コミット指示により、AssemblyVersionとAssemblyFileVersionを1.14.1.4から1.14.1.5へ更新。これまでのUI修正・関連検査・文書を日本語の箇条書きのコミット本文へまとめる。READMEは現在のコマンド一覧・Quick Commands・Ease・Del&Paste・初期全選択の操作に合わせ、配布READMEにも変更点を記載した。

`artifacts/release-1.14.1.5-20261004/check-01/` で両Releaseが警告0・エラー0、CommandCheckNative 31,455、InputNative 782、UiLifetimeChecks 10を確認。package-checkとPackageNativeも成功（19項目・1,102型）。旧形式・SDK・結合DLLのアセンブリ版とファイル版がすべて1.14.1.5であること、ZIP内DLLのSHA-256と配布DLLの一致、ZIP内READMEの版を確認した。実ChroMapperでの操作確認は含まない。

## 配布物と配置

- 配布ZIP: `artifacts/release-1.14.1.5-20261004/ChroMapper-CameraMovement-1.14.1.5.zip`
- 配置先: `C:/TOOL/ChroMapper/ChroMapper/chromapper/Plugins/ChroMapper-CameraMovement.dll`
- SHA-256: `7D7B2D2B0B5F7BAF7D34718A86EF0C5F5489A977C1AF861A2E6333279466A05E`
- 旧DLL退避先: `artifacts/release-1.14.1.5-20261004/deployment-backup/ChroMapper-CameraMovement.dll`
- 配置記録: `artifacts/release-1.14.1.5-20261004/deployment.json`

ChroMapperの停止を確認してから配置し、配布DLLと配置DLLのSHA-256一致を確認した。ChroMapperの起動・終了・操作は行っていない。実機でのドロップダウン展開、表示倍率、文字入力、既存UIとの位置関係はユーザー確認待ち。

## 初回実装の履歴

初回は承認に基づき640×55へ縮小し、上段に独立したstopとMove、幅100のドロップダウンを配置した。その後のユーザーの実機画像で、現在ブックマーク表示の狭さと選択文字の非表示が指摘された。現在は上記の750×55、Moveを下段へ移動、stopを一覧へ統合した配置に更新済み。

初回のログ・配布物・退避DLLは `artifacts/ui-compact-20261004/` に保持している。初回の配置DLLのSHA-256は `E3AD942041CDA006C3EA47336F771E2569EB73E010E9642831157C8D749B441C`。最新の配置物と取り違えないこと。

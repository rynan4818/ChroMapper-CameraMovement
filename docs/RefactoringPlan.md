# CameraMovement 段階的リファクタリング計画

作成日: 2026-09-26 / 状態: 承認済み・B00～B14主要境界自動検証完了・横断終了処理B19待ち・実機確認待ち・B15以降未完了（実施記録はRefactoringProgress.md）

## 1. 目的と作業場所

現在の機能・操作・出力の互換性を守りながら、責務の集中、共有状態、重複、リソースの所有関係、検証しづらい境界を順に整理する。一括書き換えは行わず、以下の各ブロックをさらに小さい作業単位に分け、修正と対応テストを繰り返す。

| 項目 | 確認した状態 |
| --- | --- |
| 作業リポジトリ | `D:/PROGRAM/C#/ScriptMapper/ChroMapper-CameraMovement` |
| 開始コミット | `e82b6d0b47160e64459771101fd1b6ba80351755` |
| 新規ブランチ | `refactor/cameramovement-incremental`（作成済み） |
| 開始時の状態 | `main` の未コミット変更なし。作成後の変更は本計画書と対象一覧のみ |
| ScriptMapper.Core | `D:/PROGRAM/C#/ScriptMapper/ScriptMapperCSharp`、`9e15ab3509d3793f4cac7fb5757ae2b389244875`、未コミット変更なし |
| ChroMapper参照ソース | `D:/PROGRAM/C#/ScriptMapper/ChroMapper`、`0d67a67d9b6ee750c412660a43ce34aa889378ae`、未コミット変更なし |
| Python参照 | `D:/PROGRAM/C#/ScriptMapper/Scriptmapper`、`2258f2db4b9ed00759bc9d9c1b689ae495b156a6`、未追跡ファイルあり。既存内容を保護 |
| 実行環境 | `C:/TOOL/ChroMapper/ChroMapper/chromapper`。API確認では実際のManaged DLLも基準にする |

今回確認した配置済みプラグインのSHA-256は `3615FDE95A99470E8E58A6A2533403F55ECD716A411C44EF783923B92DFB6DFD`。これは配置済みファイルの記録であり、今回のビルドや実機動作確認の結果ではない。

本計画の製品コード変更範囲はCameraMovementリポジトリ内。ChroMapper本体、Python実装、ScriptMapper.Coreの一括改修や依存ライブラリ更新は含めない。外部側の変更が必要になった場合は、理由・互換性への影響・最小差分を別途提示する。

## 2. 全体の確認範囲

開始コミットの追跡対象は118ファイル。内訳は製品C# 68ファイル・13,062行、テストC# 12ファイル・2,039行、Shaderビルド用C# 1ファイル・34行、その他37ファイル。行数は規模把握用で、削減目標にはしない。

[RefactoringCoverage.csv](RefactoringCoverage.csv) に118ファイルすべての主担当ブロック、関連ブロック、検証方法、進捗欄を記載する。計画・一覧・実施記録・ブロック検証記録も含め、現時点の一覧は235件。以降の新規ファイルも作業時に追加する。各ファイルの終了区分は「整理済み」「確認の結果、現状維持」「外部・生成物として確認済み」のいずれかとし、根拠と検証記録を残す。全ファイルの変更を目的にはしない。

| 範囲 | 製品C#数 | 確認対象 |
| --- | ---: | --- |
| Component | 14 | 起動・終了、各カメラ、Spline、ミニプレビュー、曲線、Bookmark描画、複数画面、Avatarイベント |
| UserInterface | 14 | 全画面、共通UI、入力フォーカス、キー取得、コマンド編集、Easing |
| Controller | 9 | Bookmark、ScriptMapper、Avatar、Recorder、OSC、Window、Package出力 |
| Util | 14 | 譜面コピー、投影・検査、ファイル監視、ログ、座標、Shader、OSC、タイマー |
| Input / Configuration | 4 / 3 | 独自キー、本体入力制御、設定保存・移行 |
| CameraPlus / HarmonyPatches | 2 / 6 | スクリプト再生・モデル、本体への各パッチ |
| Plugin / Properties | 1 / 1 | 登録解除、シーン接続、アセンブリ情報 |

さらに、5つのテストプロジェクト、旧形式とSDK形式の両ビルド、パッケージ処理、Shaderソースと生成物、外部DLL8本、画像、ライセンス、全README・docs、Git/エディタ設定を対象一覧に含める。外部由来のOSCコードやDLLは、出典・境界・利用方法を確認し、内部アルゴリズムを書き換えない。

## 3. 現行ソースから分かった重点箇所

以下の行番号は開始コミットのもの。構造上の懸念と、実際に再現した不具合は区別する。

| 箇所 | 確認した状態 | 計画上の対応 |
| --- | --- | --- |
| `Component/CameraMovementController.cs`（1,184行、特に836–1114） | Start・Reload・UpdateがUI、入力、Avatar、再生状態を横断 | 周辺機能を検証可能にしてから、一責務ずつ移す。最初からstaticを一括廃止しない |
| `UserInterface/UI.cs:104–658`（661行） | UI生成、全画面管理、入力所有者のキュー、フォーカス、終了処理が同居 | 生成ヘルパー、入力制御、画面管理を別の小ブロックで扱う |
| `Configuration/InputSettings.cs:114–128` | 保存、現在値の交換、キー再構築、表示更新が接続 | 保存成功後だけ実行時へ反映する順序をテストで固定 |
| `UserInterface/BookmarkCommandEditor.cs:155–349` | 編集セッション、監視、プレビュー、対象競合、範囲UIを管理 | 範囲表示と編集セッションの寿命を分ける |
| `Util/ScriptMapperInput.cs:93–159` | BaseItemコピーはQueueと参照対応表、JSON子ツリーには別の深さ・循環検査 | 長いEventグラフの安全性を保持。JSONの既存ガードを整理のついでに変更しない |
| `Controller/PackageExportController.cs`（743行） | 出力計画、変換、ファイル操作が同居 | 出力内容の決定と実際の書き込みを分ける |
| `Plugin.cs:31`、`Component/CameraMovementController.cs:683–702` | ExitとOnDestroyから終了処理を呼ぶ。初期化途中・重複終了の確認が必要 | 現在の終了動作を検証してから所有関係を整理 |
| `Controller/VRMAvatarController.cs:25` 以降 | 非同期読込後に共有状態へ反映 | シーン終了中の読込完了・失敗を試験対象にする |
| `Component/NalulunaAvatarsEventController.cs:126–148` | 共有Listを代入後にAddする箇所がある | 再現テストで影響を確認し、必要な挙動修正は構造整理と分離 |
| `build/Release.csproj:3`、旧csproj、`build-package.ps1:8–15` | ビルド経路によって配置が既定で有効 | 検証は配置無効を明示。ビルド確認だけでホストのDLLを更新しない |

## 4. 変更中に守る契約

1. **入力**: 設定ファイル `cameramovement-input.json` Version 1、35個のID、旧設定移行、未割当、修飾キー、衝突判定、原子的保存と`.bak`を維持する。保存失敗時は実行中の設定や表示を変えない。
2. **入力の所有権**: 他プラグインや別UIが停止した入力を勝手に復帰させない。`canceled`通知、押下解除待ち、キー取得中の遮断、Apply/Cancel、各カメラのDeactivateとShutdownの違いを保持する。
3. **Bookmark**: 開いた編集対象、譜面の同一性、BPM変換、同時刻順序、Undo/Redo、共同編集時の制限を保持する。CheckやCancelで本体譜面を書き換えない。Use DraftとChangeの役割を混同しない。
4. **ミニプレビュー**: Before/AfterはBookmark数であり、開くたび0。端でclampし、範囲変更だけでは生成をやり直さない。同範囲再検査の位相、Restartの開始位置、FOV、clip、透明度、終了時解放を保持する。
5. **カメラ**: CameraPlus JSONの名前・型・既定値、Delay/Durationの境界、最短角、補間、FOV継承、座標の演算順、head追従、offset/scale、可視レイヤーを保持する。
6. **ScriptMapper**: v2/v3/v4、入力の不変性、10,000イベントのNext/Prev、循環・共有参照、出力区間と数値、失敗・キャンセル時の旧出力保護を維持する。BaseItemグラフとJSON子ツリーを別契約として検証する。
7. **ライフサイクル**: 現行のシーン接続、0.5秒待機後のBookmark初期化・購読、巻戻し時のcamera→movement→blendshapeリセット順を、理由と試験なしで変えない。
8. **UI・保存**: UIは短く簡単な英語を維持する。説明はパネル内を優先し、hover表示を増やさない。設定の欠損・不正値、既存画面のSave/Cancel、ファイル形式、出力先、ログの意味を維持する。

## 5. 小ブロックの進め方

下表のB番号は整理する領域であり、1回で全部変更する単位ではない。例えばB06は「範囲計算」「範囲表示」「編集セッション」「描画資源」を別々に完了させる。

1. **着手範囲を固定**: 責務1つ、通常は製品ファイル2〜5個程度と必要な検証に絞る。横断変更になりそうなら先に分割する。
2. **現状を固定**: 既存テストで契約を確認する。検証がない高リスク境界は、現行版でも通る小さな再現入力・期待値・終了条件を先に用意する。
3. **最小限の移動・抽出**: 既存の入口を残して内部処理を移す。公開API、Unityのメッセージ名、反射で参照する名前、JSON名は個別に保護する。全面的な名前変更や整形は同時に行わない。ファイルの分割・移動時は、旧csprojの明示的Compile一覧と実ソースをリンクするテストcsprojも同じ差分で追従させ、B20まで放置しない。
4. **検証して比較**: ビルド、関連テスト、入力・出力差分、資源や購読の増減を確認する。小さいUI重複整理のためだけに実装をなぞる新規テストは作らず、既存テストと該当表示の確認を使う。
5. **完了記録**: 対象一覧へ処置・検証結果・未確認点を記録し、差分をレビューする。2026-09-26に承認された運用として、この単位で箇条書きメッセージのローカルコミットを行い、復帰先を残す。
6. **次の範囲へ**: 対応する自動検証が通ってから次に進む。失敗時はその範囲で原因を解消し、後続の依存作業を積み上げない。

計画承認後はこの手順でコード修正・テストを進める。各小ブロックのローカルコミットは上記の承認済み運用で行う。マージ、リセット、push、配布、実環境への配置は、それぞれ明示的に承認された範囲で行う。承認済み操作は繰り返し確認しない。失敗時も未コミット作業を無断で破棄せず、最後の成功状態と差分を保全する。

## 6. 実施順序と完了判定

原則はB00から順番に進める。各行の「分割する作業」を一つずつ実施する。別担当の調査や独立した試験作成は並行可能だが、同じ統括クラス・共有UIを同時編集しない。

| 順序・領域 | 分割する作業 | 検証・次に進む条件 |
| --- | --- | --- |
| **B00 基準と検証経路** | 依存DLL・Core・ソースの版を記録 → 既存5テストの実行条件を整理 → 両ビルドとパッケージの基準を取得 | 配置無効で再現。失敗は既存問題か環境問題かを分類。未実行を成功に含めない。変更前の比較対象を保存 |
| **B01 小さいUI重複** | Tooltip除去3実装を統合 → QuickCommandの5組を共通化 → UI生成ヘルパーを一種類ずつ整理 | 既存CommandCheckNative/入力UI検査。見た目、ラベル、listener回数、入力結果が変わらない |
| **B02 設定と保存** | Optionsの読み書き境界 → MovementPlayerOptions → InputSettingsの保存モデルと反映境界 | 欠損・未知・不正フィールド、旧ファイル、保存失敗、backup、設定移行。各クラスの失敗時方針を一律化しない |
| **B03 独自キー設定UI** | ShortcutCatalogの表示変換 → capture状態機械 → 設定行表示 → Apply時の再構築とラベル更新 | InputNative。全キー解放前後、閉じる/Cancel、未割当、重複、保存失敗後のcurrent・キー・表示の不変 |
| **B04 本体入力とフォーカス** | 入力状態の取得窓口 → CoreInputPolicyとHarmony接続 → UIの所有者別キュー → フォーカス/数値操作 | canceled、外部blocker、再bind、同フレームEnable/Disable、二重購読、終了後の復帰。Mapping Disableの個別条件を保つ |
| **B05 Bookmark操作と描画** | 本体のprivate API反射窓口 → Move/Undo → メニュー内Move/Spline状態 → Lines/overlayの所有関係 | BookmarkNativeとInputNative。BPM・同時刻・別譜面・Undo/Redo・Cancel・行描画。overlayの登録解除を確認 |
| **B06 編集とミニプレビュー** | Before/After計算・表示 → 編集session/監視の寿命 → Easingの表示生成と変換 → preview描画資源 | CommandCheckNativeのUI/Range/Easing/Power/Drift/描画検査。範囲変更の再生成なし、競合時書込なし、再開位相、開閉反復 |
| **B07 ScriptMapper入力** | 譜面取得と投影 → グラフコピーの責務 → JSON検査の境界 → 入力変更通知の接続 | ScriptMapperInputsとCommandCheckNative、Core SnapshotRegression。10,000イベント、Next/Prev・共有参照、v2/v3/v4、元譜面不変。現行JSONガードの境界も固定 |
| **B08 ScriptMapper実行** | 実行要求・結果 → 非同期処理とUI反映 → 監視 → C#/Pythonの保存窓口 → Python process寿命 → ログ/診断 | ScriptMapperRuntimeとInputs、Core Regression/SnapshotRegression。キャンセル/終了/連続要求、ファイル変更・失敗、古い結果の反映有無、旧出力保護 |
| **B09 再生計算と変換** | MovementScriptJsonの入出力境界 → CameraMovementの時刻/補間 → TransitionInputの変換 | 固定時刻で位置・角度・FOVを前後比較。Delay/Duration、巻戻し、loop、空データ、省略値、座標演算順・丸めを保持 |
| **B10 カメラ操作モード** | Default → Plus → Orbitの順に入力接続と操作処理を分離 → CameraControlUIのコピー/貼付・対象選択 | モードごとにInputNativeと隔離Unity検査。主/副/layout対象、切替、DeactivateとShutdown、Clear/Copy/Pasteの結果を比較 |
| **B11 Spline編集** | 入力解析 → 制御点/端点ガイド → 出力構築 → 編集開始・終了とMaterial所有 | cnct/sync、少数点、既存出力、丸め、選択変更、完了/Cancel、繰返し開閉。本体カメラ/キーの復帰を検査 |
| **B12 統括の第一段階** | preview保存状態を名前付きデータへ → Startの接続準備 → Reloadの要求組立 → Updateの呼出先整理 | B04〜B11完了後。既存入口/staticは当面残す。起動順・巻戻し順・有効無効切替・部分初期化・二重終了の特性試験 |
| **B13 Avatar読込と表示** | `.avatar`/VRMの要求と結果 → 読込とシーンへの反映境界 → scale/head/blink/animation/springbone → Shader資源 | 成功/失敗、シーン離脱中完了、再読込、体/頭/腕、avatarなし。通常モデルとVRMを別々に検査。非同期仕様変更は別差分 |
| **B14 MovementRecorder再生** | ファイル解析 → Transform対応付け → 補間/時刻 → MovementPlayerUIの設定編集 | avatarのみ/saberのみ/両方、欠損、先頭末尾、巻戻し、offset/scale、Save/Cancel、再読込。既存出力と代表フレームを比較 |
| **B15 Avatarイベント** | Nalulunaイベント変換 → 状態初期化 → BlendShape計算と適用 | 空/不正/連続イベント、複数読込、巻戻し、モデル交換。共有リストの問題は再現確認後、独立した不具合修正として提案 |
| **B16 複数画面とWindow** | 保存レイアウト → 画面要求 → Win32呼出窓口 → MultiDisplayUI | 画面数不足、解像度差、生成/閉鎖、保存/復元、Resetを比較。Win32は代替境界で自動検査し実モニターはユーザー確認 |
| **B17 OSC** | OscControllerの状態/送信要求 → transportの所有・終了 → 外部由来コードの境界とライセンス確認 | 制御されたローカル受信先でアドレス・引数型・byte列・頻度・終了後停止を比較。外部由来encoderの書換えを混ぜない |
| **B18 Package出力** | 出力名/metadata計画 → 入力変換 → ファイル操作 → PackageExportMenuUIの要求モデル | 空/無効入力、BPM/時間、選択対象、Cancel、既存出力、失敗途中、保存先を一時領域で比較。表示文字列から実パスを復元しない構造へ |
| **B19 統括の仕上げ** | 残った所有関係 → Pluginのシーン接続/解除 → パネル管理 → 資源・購読の終了手順 | B12〜B18の境界確立後。有効無効・譜面切替・再入場・繰返し終了で状態が残らないか確認。未使用コードも外部参照を調べてから扱う |
| **B20 ビルド・資産・文書** | 両csprojの差分整理 → ILRepackとresource名 → Shader生成手順 → 設定/README/ライセンス/対象一覧 | 両ビルド、全適用テスト、package内容、DLLロード、埋込resource、依存重複、配置前後hashを確認。手動確認待ちは明記 |

B01の最初の作業はTooltip除去処理だけを共通化する。QuickCommandの共通化は、その差分と検証が終わってから着手する。大きな統括クラスの解体を最初の作業にはしない。

B07ではBookmark/BPM配列順・欠落と空配列・同一BEATの安定順序を維持する。現在のファイル変更検出はサイズと更新時刻を使うため、内容hash方式への変更は構造整理と分離する。生成物・ログ・未参照JSONによる不要な再生成を防ぐ条件も保持する。

B08ではControllerとCommandCheckのSessionに似た世代管理があっても、保存の有無・寿命が違うので最初から共通schedulerへ統合しない。単一worker、同フレーム通知の次フレームへの集約、古い結果の破棄、再生中の適用保留、失敗時の直前プレビュー保持を保つ。自動プレビューは譜面・SongScript・ログを書かない。保存直前のメインスレッド整合性確認と確定処理の間にawait/yieldを挟まない。Coreの原子的保存はファイル単位であり、複数出力先をまとめたトランザクションとは扱わない。

## 7. テストの使い分け

### 既存の5系統

| 検証 | 現在の主な対象 | 実行上の区別 |
| --- | --- | --- |
| `tests/ScriptMapperRuntime` | ScriptMapper実行、キャンセル、ログ、出力 | .NET Framework 4.8、Unity周辺をstub化した検証 |
| `tests/ScriptMapperInputs` | 実際の譜面型、投影、入力監視 | ホストManaged DLLを参照し、隔離Unity環境で実行 |
| `tests/BookmarkNative` | Bookmark移動、BPM、Undo/Redo、対象保護 | 隔離Unity環境で実行 |
| `tests/InputNative` | 設定、仮想入力、blocker、capture、UI | 隔離Unity PlayMode。実ChroMapperの入力操作そのものではない |
| `tests/CommandCheckNative` | draft、グラフコピー、v2/v3/v4、Easing、範囲、描画 | 隔離Unity EditMode。描画検査はグラフィックスを有効にする |

テストプロジェクトは現在のslnに含まれないため、製品ビルド成功だけでは実行済みと判定しない。詳細な実行コマンド、ログの場所、必要なUnity Editor版はB00で記録する。既存 `tests/InputNative/UnityRunner.cs.txt` を基点にし、使い捨ての手順だけに依存しない。

Core側の `tests/Regression` はPython互換fixtureが現在162入力、出典はPython `f18b4e3`。現在のPython HEADと同一だと見なさない。比較条件はCoreの現行テストに合わせ、構造・真偽値・配列長の一致と数値の絶対1e-8/相対1e-10を維持する。`tests/SnapshotRegression` はfile/snapshot一致・非書込・snapshot独立性を検査する。期待値の生成元をC#出力へ置き換えず、失敗を隠す許容値拡大もしない。

### 実行するタイミング

- **各小ブロック**: ビルドと直接関連する検査。コードが変わらない低影響の文書修正だけなら文書・参照整合性を確認する。
- **B06終了**: 全5系統の基準との差、入力・Bookmark・プレビューの統合確認。
- **B12終了**: 全5系統にカメラ/Spline/ライフサイクルの追加検査を加える。
- **B19終了**: Avatar、Recorder、外部連携の追加検査を含めて全体を確認する。
- **B20終了**: 最終package/loader/resourceと、必要なユーザー確認結果を突き合わせる。

同じ成功検査を理由なく繰り返すのではなく、変更・失敗・共有境界の影響に応じて範囲を広げる。長いグラフなどの判定数を、機能数や実機確認数として表示しない。

### 追加検証の優先順位

既存検査が薄いのは、UI自身の同フレーム入力競合、設定保存失敗、完全なシーン再入場、VRM/Avatar、MovementRecorder、Naluluna、Package出力、複数画面。該当ブロックに入る直前に、正常系だけでなく終了・失敗・再実行を固定する検査を追加する。新しい共通テスト基盤を先に大規模開発せず、必要な境界を一つずつ用意する。

## 8. 自動検証とユーザー確認の境界

ビルドは `DeployToChroMapper=false` を明示する。現行の `build-package.ps1` は配置まで行うため、検証専用の用途でそのまま呼ばない。基準取得では `build/Release.csproj` を直接指定し、BuildとPackageの両方で配置を無効にする。従来csproj経路でも同じプロパティを明示する。

ChroMapperの起動・再起動・UI操作は自動化せず、ユーザーによる確認とする。配置する段階では承認範囲を確認し、実行中でDLLがロックされていたら上書きや強制終了を行わない。配置後は元DLLと配置先のSHA-256を比較する。

| ユーザー確認のまとまり | 確認項目 |
| --- | --- |
| 入力・編集（B06後） | More Settings、Keybinds、Mapping Disable、Change/Check/Del/Move、IME/フォーカス、Before/After、他プラグインとの入力共存 |
| カメラ（B12後） | Default/Plus/Orbit、主/副カメラ、Spline、再生/巻戻し、プレビューと本体の独立、譜面の再入場 |
| Avatar・外部連携（B19後） | 通常Avatar/VRM、Recorder/Saber、Naluluna、複数モニター、OSC、package出力と再読込 |

自動検証完了と実機確認待ちは別に記録する。手動確認待ちの影響を受けない独立ブロックは進められるが、未確認の挙動を前提に依存改修を重ねない。全体完了は必要な手動確認結果も揃ってからとする。

## 9. 不具合候補・保留事項の扱い

- 初期化途中や重複終了、非同期読込の遅延結果、共有Listの変更は、まず再現条件を固定する。問題が再現した場合、互換性維持の抽出と修正を別差分にし、変更後の動作を説明する。
- `Options`と`MovementPlayerOptions`は不正値の扱いが異なる。共通化を理由に仕様を統一しない。
- Timerなど宣言以外の使用が見つからないコードも、公開利用・反射・Unity・外部プラグインからの参照を確認してから削除候補にする。単なる検索結果だけで削除しない。
- Shader/外部DLLは、ファイルを動かすだけでもresource名やILRepackの動作に影響し得る。ソース、生成方法、依存、ライセンスを確認し、理由のない再生成・更新を避ける。
- 確認済みソース・DLLの版が途中で変わった場合は、影響する基準を取り直す。外部リポジトリの未追跡ファイルや利用中のデータを整理対象にしない。

## 10. 完了条件と記録

全体の完了条件は、対象一覧の未処理がなく、保存・出力・操作の契約に未説明の差がなく、適用する自動検証と必要なユーザー確認が完了し、両ビルドとpackageの再現手順が残っていること。残す結合やstaticがある場合は、その理由を記録する。抽象化の数やファイル数の増減だけで完了を判断しない。

各小ブロックの記録は次の様式にする。

| 項目 | 記入内容 |
| --- | --- |
| ID / 責務 | 例: B01-1 / Tooltip除去の共通化 |
| 対象と変更理由 | ファイル、移した責務、維持した入口 |
| 変更前の契約 | 入力・状態・期待する出力や副作用 |
| 自動検証 | コマンド、依存版、結果、ログの場所 |
| UI・実機確認 | 実施済み / 該当なし / ユーザー確認待ちと項目 |
| 未確認・差異 | 既存問題と今回生じた問題を区別 |
| Git | 差分の範囲、承認済みならコミットIDと箇条書きメッセージ |
| 次の作業 | 合格した境界を前提にした次の小ブロック |

本計画作成時点では、ブランチ作成・ソース調査・対象一覧作成までを実施した。今回の製品コード変更、テスト実行、コミット、配置は行っていない。計画承認後、B00の基準確認を行い、B01-1から小さな変更と検証を開始する。

2026-09-26更新: 計画とブロックごとのローカルコミットが承認された。B00の基準取得結果、旧形式ビルドの言語指定条件、再現手順は [RefactoringProgress.md](RefactoringProgress.md) に記録する。

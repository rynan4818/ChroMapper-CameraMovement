# ChroMapper本体の入力とMapping Disableの既定停止対象

調査日: 2026-09-23。個別設定機能の初期値は、追加前のMapping Disableと同じ停止対象です。

## 読み方

「停止対象」はCameraMovementのMapping Disableが通常の適用条件を満たすとき、その入力グループのコールバックを停止するという意味。「停止しない」はCameraMovementの通常設定によって止めないという意味で、本体側の画面状態や他のロックを解除するものではない。

CameraMovementがON、Mapping DisableがONで、More Settingsなどの関連パネル表示、サブカメラ、カメラ移動、UI表示制御、ブックマーク線表示のいずれかの適用条件を満たす状態を対象とした。文字入力中・CameraMovementのカメラ操作中の追加停止は別に記載する。

「キー」は本体既定値。インストール先のInput.dllから抽出した定義と本体ソースは、47グループ・161アクション・296バインドのグループ名、アクション名、バインド名、パスが一致した。調査時点の保存済み本体キー上書きは0件。

本体の設定画面では、+で始まるグループや操作は内部用として扱われる。=で始まる操作は修飾キーを含む他の入力があっても維持する扱いで、画面の表示名では=を外している。本資料は対応を確認できるよう元の名前を載せる。

この表は入力処理の停止対象をコードから整理した資料であり、実ChroMapper上で全161操作を実行して確認した結果ではない。停止対象でも、ボタンから同じ機能を呼ぶ経路まで止めることはない。

## グループ一覧

| グループ | 既定の通常時 | アクション数 |
|---|---|---|
| Camera | 停止対象 | 16 |
| +Utils | 停止対象 | 4 |
| Actions | 停止対象 | 5 |
| Placement Controllers | 停止対象 | 5 |
| Note Placement | 停止対象 | 9 |
| Event Placement | 停止対象 | 10 |
| Workflows | 停止しない | 11 |
| Event UI | 停止しない | 7 |
| Saving | 停止しない | 2 |
| Bookmarks | 停止しない | 3 |
| Refresh Map | 停止しない | 1 |
| Platform Solo Light Group | 停止対象 | 1 |
| Platform Disableable Objects | 停止しない | 1 |
| Playback | 停止しない | 2 |
| Timeline | 停止しない | 4 |
| Timeline Navigation | 停止対象 | 3 |
| Editor Scale | 停止しない | 2 |
| Beatmap Objects | 停止しない | 6 |
| Note Objects | 停止対象 | 4 |
| Obstacle Objects | 停止対象 | 4 |
| Event Objects | 停止対象 | 3 |
| Custom Events Container | 停止対象 | 3 |
| Node Editor | 停止対象 | 1 |
| BPM Tapper | 停止対象 | 1 |
| Pause Menu | 停止しない | 1 |
| Selecting | 停止対象 | 1 |
| Modifying Selection | 停止対象 | 8 |
| UI Mode | 停止しない | 7 |
| Song Speed | 停止しない | 2 |
| Cancel Placement | 停止対象 | 1 |
| BPM Change Objects | 停止対象 | 2 |
| Event Grid | 停止対象 | 5 |
| MenusExtended | 停止しない | 2 |
| Debug | 停止しない | 1 |
| Strobe Generator | 停止対象 | 1 |
| Lightshow | 停止しない | 1 |
| Box Select | 停止対象 | 1 |
| Laser Speed | 停止対象 | 1 |
| Audio | 停止しない | 2 |
| Dialog Box | 停止対象 | 5 |
| United Mapping | 停止対象 | 2 |
| Arc Objects | 停止対象 | 3 |
| Chain Objects | 停止対象 | 3 |
| Arc Placement | 停止対象 | 1 |
| Chain Placement | 停止対象 | 1 |
| NJS Event Objects | 停止対象 | 1 |
| Switch Version | 停止対象 | 1 |

## 追加の一時停止と注意する入力

- CameraMovementの標準方式・CameraPlus方式・注視点方式のカメラ操作中は、TimelineとPlaybackを追加で停止する。ホイール時刻移動とSpace再生も対象になる。
- プラグインの文字入力中は、Mapping Disable適用中ならBookmarks / Editor Scale / Song Speed / Playback / UI Mode / Pause Menu / Audio / Lightshow / Debug / MenusExtended / Platform Disableable Objects / Refresh Map / Event UI / Workflowsをさらに停止する。適用外では、Beatmap Objects / Saving / Timeline以外のグループを文字入力用に停止する。
- Beatmap Objectsは通常時に止めていない。Shift+左クリックの選択、Shift+中クリックのクイック削除、Delete Toolが有効なときの左クリック削除が残る。Delete / Backspaceによる選択物削除とは別の経路。
- Workflowsを止めていないため、M / Alt+M / Shift+Mのミラー操作やツール切替も残る。Event UIも止めていない。
- +Utilsの修飾キー用コールバックは本体ソースで空。グループを止めても物理キーやInputActionそのものが無効になるわけではない。同グループのマウス位置更新コールバックは停止対象。
- Dialog BoxはCMUI系の入力グループ名。旧来のPersistentUIによる確認画面のボタンクリックや、TMP等の標準UI入力すべてを指すものではない。
- F9 / F10 / F12 / Insertはいずれも本体の既定入力定義に0件。F11はフルスクリーン、Right ShiftはBPM Tapperに割当がある。

## Camera

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Hold to Move Camera | Mouse Right |  |
| =Move Camera Forward | W |  |
| =Move Camera Backward | S |  |
| =Move Camera Left | A |  |
| =Move Camera Right | D |  |
| +Rotate Camera | Mouse Delta | 内部入力 |
| =Elevate Camera | Space |  |
| =Lower Camera | Ctrl |  |
| Attach to Note Grid | Ctrl + R |  |
| Toggle Fullscreen | F11 |  |
| Location 1 | F5 |  |
| Location 2 | F6 |  |
| Location 3 | F7 |  |
| Location 4 | F8 |  |
| Second Set Modifier | Shift |  |
| Overwrite Location Modifier | Ctrl |  |

## +Utils

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Control Modifier | Ctrl / Left Ctrl / Right Ctrl | 内部入力。本体の対応コールバックは空 |
| Alt Modifier | Alt | 内部入力。本体の対応コールバックは空 |
| Shift Modifier | Shift | 内部入力。本体の対応コールバックは空 |
| Mouse Movement | Pointer Position | 内部入力 |

## Actions

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Undo (Method 1) | Ctrl + Z |  |
| Undo (Method 2) | Ctrl + Shift + Y |  |
| Redo (Method 1) | Ctrl + Y |  |
| Redo (Method 2) | Ctrl + Shift + Z |  |
| User Trace | Ctrl + Mouse Right |  |

## Placement Controllers

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Place Object | Mouse Left |  |
| Initiate Click and Drag | Alt + Mouse Left |  |
| Initiate Click and Drag at Time | Alt + Mouse Right |  |
| +Mouse Position Update | Pointer Position | 内部入力 |
| Precision Placement Toggle | Q |  |

## Note Placement

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Down Note | S |  |
| Right Note | D |  |
| Up Note | W |  |
| Left Note | A |  |
| Dot Note | F |  |
| Up Left Note | NUMPAD7 |  |
| Up Right Note | NUMPAD9 |  |
| Down Right Note | NUMPAD3 |  |
| Down Left Note | NUMPAD1 |  |

## Event Placement

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Rotation: 15 Degrees | 1 |  |
| Rotation: 30 Degrees | 2 |  |
| Rotation: 45 Degrees | 3 |  |
| Rotation: 60 Degrees | 4 |  |
| Negative Rotation Modifier | Shift |  |
| Rotate In Place Left | Q |  |
| Rotate In Place Right | E |  |
| Rotate In Place Modifier | Shift |  |
| Half Float Value Modifier | X |  |
| Zero Float Value Modifier | Z |  |

## Workflows

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Toggle Right Button Panel | TAB |  |
| Update Swing Arc Visualizer | I | 本体の対応コールバックは空 |
| Toggle Note or Event | Alt + Q |  |
| Place Red Note or Event | 1 |  |
| Place Blue Note or Event | 2 |  |
| Place Bomb | 3 |  |
| Place Obstacle | 4 |  |
| Toggle Delete Tool | 5 |  |
| Mirror | M |  |
| Mirror in Time | Alt + M |  |
| Mirror Colours Only | Shift + M |  |

## Event UI

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Type On | W |  |
| Type Flash | A |  |
| Type Off | S |  |
| Type Fade | D |  |
| Toggle Precision Rotation | R |  |
| Swap Cursor Interval | X |  |
| Type Transition | C |  |

## Saving

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Save | Ctrl + S |  |
| SaveQuest | Shift + Ctrl + S |  |

## Bookmarks

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Create New Bookmark | B |  |
| Next Bookmark | ] |  |
| Previous Bookmark | [ |  |

## Refresh Map

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Refresh Map | Ctrl + Shift + R |  |

## Platform Solo Light Group

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Solo Event Type | Shift + S |  |

## Platform Disableable Objects

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Toggle Platform Objects | L |  |

## Playback

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Toggle Playing | Space | カメラ操作中は追加停止 |
| Reset Time | ; | カメラ操作中は追加停止 |

## Timeline

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| +Change Time and Precision | Wheel Y | 内部入力 カメラ操作中は追加停止 |
| Change Precision Modifier | Ctrl | カメラ操作中は追加停止 |
| Precise Snap Modification | Shift | カメラ操作中は追加停止 |
| Precisely Change Time and Precision | Ctrl + Shift + Wheel Y | カメラ操作中は追加停止 |

## Timeline Navigation

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Go To Beat | G |  |
| Move Cursor Forward | . |  |
| Move Cursor Backward | , |  |

## Editor Scale

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Decrease Editor Scale | Alt + - |  |
| Increase Editor Scale | Alt + = |  |

## Beatmap Objects

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Select Objects | Shift + Mouse Left |  |
| Mass Select Modifier | Ctrl |  |
| Quick Delete | Shift + Mouse Middle |  |
| Delete Tool | Mouse Left |  |
| +Mouse Position Update | Pointer Position | 内部入力 |
| Jump to Object Time | Alt + Shift + Mouse Left |  |

## Note Objects

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Update Note Direction | Alt + Wheel Y |  |
| Update Note Precise Direction | Shift + Alt + Wheel Y |  |
| Invert Note Colors | Mouse Middle |  |
| Quick Direction Modifier | Alt |  |

## Obstacle Objects

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Toggle Hyper Wall | Mouse Middle |  |
| +Change Wall Duration | Alt + Wheel Y | 内部入力 |
| Change Wall Upper Bound | Shift + Wheel Y |  |
| Change Wall Lower Bound | Alt + Shift + Wheel Y |  |

## Event Objects

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Invert Event Value | Mouse Middle |  |
| Tweak Event Main | Alt + Wheel Y |  |
| Tweak Event Alternative | Alt + Shift + Wheel Y |  |

## Custom Events Container

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Assign Objects to Track | T |  |
| Set Track Filter | Shift + T |  |
| Create New Event Type | Ctrl + Shift + T |  |

## Node Editor

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Toggle Node Editor | N |  |

## BPM Tapper

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Toggle BPM Tapper | Right Shift |  |

## Pause Menu

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Pause Editor | Esc |  |

## Selecting

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Deselect All | Ctrl + A |  |

## Modifying Selection

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Delete Objects | DELETE / BACKSPACE |  |
| Cut | Ctrl + X |  |
| Paste | Ctrl + V |  |
| Copy | Ctrl + C |  |
| Overwrite Paste | Shift + Ctrl + V |  |
| Shifting Movement | up=UPARROW + down=DOWNARROW + left=LEFTARROW + right=RIGHTARROW |  |
| Activate Shift in Time | Shift |  |
| Activate Shift in Place | Ctrl |  |

## UI Mode

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Toggle UI Mode | Ctrl + E |  |
| Toggle UI Mode Reverse | Ctrl + Q |  |
| Toggle UI Mode (Normal) | Ctrl + 1 |  |
| Toggle UI Mode (Hide UI) | Ctrl + 2 |  |
| Toggle UI Mode (Hide Grids) | Ctrl + 3 |  |
| Toggle UI Mode (Preview) | Ctrl + 4 |  |
| Toggle UI Mode (Playing) | Ctrl + 5 |  |

## Song Speed

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Decrease Song Speed | - |  |
| Increase Song Speed | = |  |

## Cancel Placement

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Cancel Placement | Mouse Right |  |

## BPM Change Objects

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Replace BPM | Ctrl + Mouse Middle |  |
| Tweak BPM Value | Alt + Wheel Y |  |

## Event Grid

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Toggle Light Propagation | P |  |
| Cycle Light Propagation Up | PAGEUP |  |
| Cycle Light Propagation Down | PAGEDOWN |  |
| Toggle LightId Mode | Alt + P |  |
| Reset Rings | NUMPAD0 |  |

## MenusExtended

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Tab | TAB |  |
| Leave Menu | Esc |  |

## Debug

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Toggle Debug Console | Backquote |  |

## Strobe Generator

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Quick Strobe Gen | Shift + C |  |

## Lightshow

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Toggle Lightshow Mode | Shift + L |  |

## Box Select

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Activate Box Select | Ctrl |  |

## Laser Speed

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Activate Top Row Input | Alt |  |

## Audio

通常時: **停止しない**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Toggle Hitsound Mute | Alt + F1 |  |
| Toggle Metronome Mute | Alt + F2 |  |

## Dialog Box

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Close Dialog Box | Esc |  |
| Navigate Down | TAB |  |
| Navigate Up | Shift + TAB |  |
| Attempt Quick Submit | Enter |  |
| Attempt Quick Submit Alt | Numpad Enter |  |

## United Mapping

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Kick Player | Shift + Mouse Left |  |
| Ban Player | Shift + Mouse Middle |  |

## Arc Objects

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| InvertArcColor | Mouse Middle |  |
| ChangingMu | Alt + Wheel Y |  |
| ChangingTmu | Shift + Wheel Y |  |

## Chain Objects

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| TweakChainCount | Alt + Wheel Y |  |
| InvertChainColor | Mouse Middle |  |
| TweakChainSquish | Shift + Wheel Y |  |

## Arc Placement

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| SpawnArc | V |  |

## Chain Placement

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| SpawnChain | C |  |

## NJS Event Objects

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| Tweak NJS Value | Alt + Wheel Y |  |

## Switch Version

通常時: **停止対象**。

| 操作名 | 既定キー・入力 | 補足 |
|---|---|---|
| SwitchingVersion | Alt + Shift + . |  |

## 根拠ファイル

- [現在のMapping Disableの判定と除外グループ](D:/PROGRAM/C%23/ScriptMapper/ChroMapper-CameraMovement/ChroMapper-CameraMovement/UserInterface/UI.cs:51)
- [通常時の停止の適用条件](D:/PROGRAM/C%23/ScriptMapper/ChroMapper-CameraMovement/ChroMapper-CameraMovement/UserInterface/UI.cs:398)
- [本体入力の元定義](D:/PROGRAM/C%23/ScriptMapper/ChroMapper/Assets/Input/Master.inputactions)
- [本体のコールバック停止と所有者管理](D:/PROGRAM/C%23/ScriptMapper/ChroMapper/Assets/__Scripts/Input/CMInputCallbackInstaller.cs:95)
- [本体のKeybinds UI](D:/PROGRAM/C%23/ScriptMapper/ChroMapper/Assets/__Scripts/UI/Options/Keybinds/OptionsInputActionController.cs:89)
- [CameraMovement入力設定の設計計画書](C:/Users/Ryuichi/.codex/visualizations/2026/09/23/01a0ce09-66e7-7303-83ad-7c2d5a324228/CameraMovement-keybind-design.md)

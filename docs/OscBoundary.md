# OSCの送信境界

入口は `OscController.Connect/SendState/Disconnect`。transportは `OscClient`、byte生成は外部由来の `OscPacketEncoder` と `OscDataTypes`。公開APIと元の出典commentを維持する。

- 宛先はOptionsの既存field `ocsAddress` / `ocsPort`（綴りも保存互換として維持）。ConnectはUDP socketの準備を示し、相手機器からの応答確認を意味しない。
- アドレス `/camera/info`、型タグ `,sffffffffff`、先頭文字列 `Camera`、position xyz、quaternion xyzw、FOV、beat、secondsの順。既定の送信は80byte、floatはnetwork byte order。
- Updateは時刻/Reloadの変化で1回、カメラpose/FOV変化で別に1回送信する。同じframeで両方変わると2回、変化がなければ0回。この頻度は最適化として変更していない。
- 再Connectは旧socketを閉じる。Disconnectは反復可能、終了後SendStateはfalse。構築時のIP/port/Connect例外では確保済みsocketを解放して例外を返す。
- 外部encoderには4096byteの固定bufferと共有のfloat変換bufferがある。現在の利用は短い固定ASCII文字列と10float、Unityの単一thread。任意長/非ASCII/並列送信のために流用する場合は別途互換性を検討する。

`tests/InputNative/OscChecks.cs` は127.0.0.1の一時portでwire/回数/接続寿命25項目、`ControllerUpdateChecks.cs` はUpdate内の呼出順・回数を検査する。実機の外部受信ソフト、broadcast、実ChroMapperでの終了は未確認。

元ファイルは[CameraPlus](https://github.com/Snow1226/CameraPlus)からコピー・修正した旨と[OscJack](https://github.com/keijiro/OscJack)の出典を持つ。現在のCameraPlusは[MITの表示](https://github.com/Snow1226/CameraPlus/blob/master/LICENSE)、OscJackは[public domainの宣言](https://github.com/keijiro/OscJack/blob/master/LICENSE)がある。取り込み時のupstream commitは記録から特定できていないため、現在のupstreamと同一のソースだとは扱わない。

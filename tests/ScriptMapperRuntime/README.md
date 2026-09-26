# ScriptMapper実行制御の検査

製品のController/Logger/FileWatcherを直接Compileし、Unityとホスト側だけをstubにした.NET Framework 4.8検査です。実ChroMapperの起動は不要です。

```powershell
dotnet build tests/ScriptMapperRuntime/ScriptMapperRuntime.csproj -c Release -p:NuGetAudit=false
& ./tests/ScriptMapperRuntime/bin/Release/net48/ScriptMapperRuntime.exe
```

専用の `ScriptMapperPythonChild/PythonProcessFixture.csproj` も自動buildされ、WinExeの子実行ファイルが出力directoryへcopyされます。Runtimeと子exeを揃えて実行してください。子は独自marker付きの一時directoryだけを扱い、画面を開かず、待機には上限があります。

- generationの集約・取消・保存gate・旧結果保護はstubで制御します。実hostの譜面保存そのものの検証ではありません。
- Coreは実ライブラリを使用します。生成出力・logは検査用scratchへ保存し終了時に除去します。
- Python経路は専用の実child processで開始・待機・timeout・終了・出力受入を確認します。実Pythonスクリプトの互換性検査ではありません。
- LoggerとFileWatcherは実製品ソースを使います。Watcherの境界検査は登録callbackへ決定的に通知し、OS通知の統合は別のScriptMapperInputsで検証します。

最新の検査件数・結果・既知の制限は [実施記録](../../docs/RefactoringProgress.md) と [ブロック記録](../../docs/refactoring/) を参照してください。製品のbuildや配置はこの検査と別です。

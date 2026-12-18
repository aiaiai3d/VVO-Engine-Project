# VVO Engine — development environment

## 現在の範囲

人工発声器官エンジンの開発基盤。現在の音は出力経路確認用の220 Hz正弦波であり、
母音・声門音源・声道・音響空間はまだ実装していません。

## 環境

| 項目 | 固定・確認した構成 |
| --- | --- |
| OS | Windows |
| .NET SDK | 11.0.101（global.json） |
| 音声コア | C# 9 / .NET Standard 2.1 / UnityEngine依存なし |
| CLI・検証 | .NET 11 / 外部NuGetパッケージなし |
| Unity | 6000.6.10f1 |
| Editor実体 | F:\unitydata\6000.6.10f1\Editor\Unity.exe |
| Unityテンプレート | 同Editor付属 com.unity.template.urp-blank-17.2.6.tgz |
| Unity CLI | 1.0.1（1.4.0更新通知あり、更新は実施せず） |
| Git | 2.55.0.windows.5 |

Unity Hub/CLIのEditor登録一覧は空でしたが、Editor実体は存在します。
テンプレートのAssets・Packages・ProjectSettingsを展開し、付属Libraryキャッシュはコピーしていません。
Unityプロジェクトの新規クラウドリンク、サインイン、ライセンス有効化、規約の代理同意は行っていません。

## ビルド・WAV生成

このフォルダーをPowerShellで開いて実行します。

```powershell
.\scripts\Build.ps1
```

1. ソリューションをReleaseビルド。
2. 13項目の音声基盤チェックを実行。
3. `artifacts/audio/diagnostic-220hz.wav` と同名JSONを出力。
4. コアDLLをUnityの `Assets/Plugins` へ同期。

テスト音は48 kHz、16-bit PCM、モノラル、2秒、ピーク約-20 dBFS。
JSONには設定・ピーク・RMS・SHA-256を記録します。自動再生はしません。
Build.ps1は既定の生成物を再生成します。比較用に保存したい音は別名で保管してください。
プロジェクトローカルのNuGet.Configは外部ソースを空にしてあり、現在のビルドはダウンロード不要です。
追加パッケージが必要になった時点で、ソースと依存を明示的に追加します。

ビルドサーバーはこの実行環境で起動できなかったため、常駐サーバー・共有コンパイルを無効化しています。
移動後の再検証では並列ビルドも失敗したため、`-m:1` で単一プロセスに固定しています。
初回の.NET起動ではSDKがHTTPS開発証明書のインストールを報告しました（信頼設定は実行していません）。
以後のスクリプトでは証明書の自動生成とグローバルツールPATHへの追加を無効化しています。

## Unity

Unity Hubの「既存プロジェクトを追加」で、このフォルダー配下の `Unity/VVO.Unity` を選び、
6000.6.10f1で開きます。初回はパッケージ取得・インポートや既存ライセンスの確認が必要になる場合があります。

コンパイル成功後、`VVO > Audio Workbench` にテスト音の再生・停止・WAV保存ボタンが現れます。
この作業台は開発用Editorウィンドウです。最終版の実行アプリやリアルタイム調音UIではありません。

### 今回の確認結果（2026-12-18）

#### 通常のUnity Hubから起動したEditorでの確認（23:07以降）

- Unity 6000.6.10f1でSampleSceneが開き、`VVO > Audio Workbench` の表示・操作に成功。
- 作業台から `artifacts/audio/unity-gui-diagnostic-220hz.wav` を出力（192,044 bytes）。
  .NET版とSHA-256が完全一致：`042D0FDE77CBEE03A3BB12B6859F8548BDBA64177F80FBDD77CD0B7B0AA27447`。
  Unity上でのコアDLL読み込み・診断音生成・PCM WAV書き出しを確認済みです。
- 書き出し後のConsoleはログ0・警告0・エラー0（クリア操作なし）。音声の実再生・聴取は未検証です。
- 通常起動では作業可能です。下記のライセンスIPC/WMIエラーは制限環境からのバッチ起動時の記録であり、
  通常Editorでの読み込み失敗を意味しません。ヘッドレス検証の成功とは区別します。
- 制限環境からのPipeline導入はENOTFOUNDで失敗しましたが、その後ユーザーが通常のPowerShellから
  `com.unity.pipeline` 1.1.0を導入。manifestへの追加を確認済みです。
- ユーザーの `unity status --format json` は本プロジェクトのUnity 6000.6.10f1を `ready` と報告。
  通常のPowerShellからのCLI接続は成功しています。
- エージェント側の制限環境では同じ時点でも `STATUS_NO_INSTANCES` となりました。
  通常PowerShellからの接続成功と、エージェントからの直接操作の可否は別です。
- ルートのGit初期化はユーザーの通常PowerShellで成功（main）。初回コミットは未完了です。
  `Unity/VVO.Unity/.git` に既存の別リポジトリ（初回チェックイン `1541e96`）が見つかり、
  Unity側の既存Git履歴は `artifacts/git-backup/Unity.git` へ退避済みです。
  UnityファイルとPipeline導入変更を含め、ルートのGitへステージされています。

#### 移動後のビルド・バッチ起動の記録

- 作業ルート：`F:\unitydata\VVO Engine Project`。移動先で欠落していた `scripts/Build.ps1` と
  `scripts/VerifyUnity.ps1` を復元しました。スクリプトは自身の位置からプロジェクトルートを解決します。
- 移動後の再検証：Releaseビルド成功（警告0・エラー0）、13チェック成功、WAV再生成、Unity用DLL同期成功。
  同期前後のDLLのSHA-256一致も確認済みです。
  診断WAVのSHA-256：`042D0FDE77CBEE03A3BB12B6859F8548BDBA64177F80FBDD77CD0B7B0AA27447`。
- Unity CLIは1.0.1。1.4.0への更新通知がありますが、更新確認先への接続がENOTFOUNDで失敗し、更新は未実施です。
- Gitは移動先でも `git init -b main` がPermission deniedとなり、`.git` は作成されていません。
- 移動後のUnity検証もライセンスIPC接続拒否とWMIのUnauthorizedAccessExceptionを記録。
  ライセンス初期化は74.81秒で失敗し、その後の再接続も失敗しました。
  後続ログにはBurstコンパイラーサーバーの名前付きパイプが見つからないエラーもあります。
  実行セッションの最終終了コードは回収できていないため、タイムアウト終了かどうかは未確定です。
  `VVO_SETUP_OK` とUnity生成WAVは未確認で、インポート・C#コンパイル・音声再生は未検証です。
  この結果だけではライセンス失効とは判断できません。

初回構築時の記録：

- .NET側：Releaseビルド成功（警告0・エラー0）、13チェック成功、WAV出力成功。
- Unity側：Editor起動まで確認。ライセンスIPC接続が拒否され、60秒の初期化タイムアウトを記録。
  WindowsのWMIアクセス拒否もあり、制限された実行環境が関係している可能性があります。
  ライセンス失効とは断定できません。Unityのインポート・C#コンパイル・作業台の再生は未検証です。
- ユーザー側でUnity Hubを通常起動し、本プロジェクトを6000.6.10f1で開くことが残っています。
  サインインやライセンス、規約画面が出た場合は本人のアカウントで確認してください。
- Git初期化は権限制約で未完了です。

ヘッドレスの読み込み検証:

```powershell
.\scripts\VerifyUnity.ps1
```

成功条件は終了コードだけでなく、ログの `VVO_SETUP_OK` と、Unity/.NET両方のWAVのSHA-256一致です。
ログは `artifacts/logs/unity-setup.log` に置きます。
検証はUnity CLI経由で実行し、既定のタイムアウトは300秒です。既存の検証ログとUnity生成WAVは
日時付きの `.bak` に退避し、過去の成功結果を誤認しないようにしています。

## 構成

- `src/VVO.Core`：音声コアとPCM WAV出力。音声処理の正本。
- `tools/VVO.Render`：WAVと評価用メタデータの生成。
- `tests/VVO.Checks`：外部テストフレームワーク不要の検証。
- `Unity/VVO.Unity`：URPプロジェクトと開発用作業台。
- `scripts`：再現可能なビルド・検証手順。
- `artifacts`：生成音声とログ（Git対象外）。

コアを編集したらBuild.ps1でDLLを同期します。Unity側でDLLを直接変更しません。
.NET 11はツール側だけで使用し、Unityへ渡すコアは.NET Standard 2.1です。

## 変更管理

ルートの `git init -b main` は通常PowerShellで完了しました。
エージェントの実行環境では `.git` への書き込みが制限されています。
入れ子だった `Unity/VVO.Unity/.git` はGit対象外の `artifacts/git-backup/Unity.git` へ退避済みで、
ルートで一括管理します。既存のUnity側履歴は削除せず保持しています。
Unityの属性マクロ（lfs / unity-json / unity-yaml）はルートの `.gitattributes` に移しました。
属性変更を反映するため、初回コミット前に `git add --renormalize .` を実行してください。
通常のローカルPowerShellで以下を実行できます。

```powershell
git add .
git status
git commit -m "Set up VVO audio development environment"
```

Library、bin、obj、artifacts、.local、生成DLLがステージされていないことを確認してください。

## 次の実装

1. 簡易声門音源と固定声道の接続。
2. 最初の「あ」の候補音と、その身体パラメーターの保存。
3. 舌・顎・唇と5母音の遷移。
4. 放射・距離・反射・残響を含む比較再生。

音質の主観評価はまだ実施していません。現在の成功条件は開発基盤と出力形式の成立です。

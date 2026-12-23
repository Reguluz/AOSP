# AOSP · Alliance of Opensource Sound Plugins

[简体中文](README.md) · [English](README.en.md) · **日本語** · [規約・ライセンス表記](AGREEMENT.md#aosp-プロジェクト規約およびライセンス表記)

AOSP は GitHub・GitLab・Codeberg からオーディオプラグインの更新を追跡し、導入・更新・アンインストールできる軽量マネージャーです。Windows・Linux・macOS の **VST3 / CLAP**、Windows・macOS の **AAX**、macOS の **AUv2** に対応し、簡体字中国語・English・日本語の切り替えと AOSP 本体の自動更新確認を備えています。

## クイックスタート

- **Windows x64**：[GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) から `win-x64.zip` をダウンロードし、書き込み可能なフォルダへ展開して `AOSP.exe` を実行します（.NET ランタイム不要）。
- **macOS（Apple Silicon / Intel）**：[GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) から対応する `macos-*.zip` をダウンロードし、展開した `AOSP.app` を「アプリケーション」へ移動します。初回起動時に macOS が AOSP を検証できず起動をブロックした場合は、下記の手順で配布元とチェックサムを確認してください。その後、「システム設定 → プライバシーとセキュリティ」で AOSP の**「このまま開く」**を手動で選択してください。
- **Linux（x64 / arm64）**：[GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) から `linux-*.tar.gz` をダウンロード・展開し、`./AOSP` を実行します（.NET 10 SDK で `dotnet run --project src/Aosp.Desktop` から起動することもできます）。

### macOS で初めて開くとき

このビルドはアドホック署名済みですが、Apple の公証を受けていません。Apple が AOSP にマルウェアが含まれていないことを確認できないと表示されたら、上記の公式リリースから取得した ZIP であることと、SHA-256 が同じリリースの `SHA256SUMS.txt` と一致することを確認してください。

1. 「アプリケーション」の `AOSP.app` をダブルクリックし、警告画面で「完了」をクリックします。
2. 「システム設定 → プライバシーとセキュリティ」の「セキュリティ」までスクロールし、AOSP の「このまま開く」をクリックします。
3. 必要に応じてパスワードまたは Touch ID で認証し、「開く」をクリックします。

例外は AOSP のみに適用されます。破損やコンピュータへの危害を示す警告が出た場合は中止してください。[Apple サポート](https://support.apple.com/ja-jp/102445)も参照してください。

## 使い方

1. **設定**から表示言語の切り替え、対象フォーマットの選択、導入フォルダの指定ができます（Windows の VST3 初期パスは `C:\Program Files\Common Files\VST3`）。
2. **購読追加**からリポジトリ URL を登録します（「JSON 編集」で `subscriptions.json` を直接編集し **F5** で再読み込みも可能）。**インストール**や**更新**の前に DAW を終了し、完了後にプラグインを再スキャンしてください。
3. **Win / Mac / Linux** をクリックすると、最新リリースの添付ファイル、ダウンロードリンク、説明文から判定した対応 OS で一覧を絞り込めます。もう一度押すと解除できます。ダウンロード対象は常にこの端末の OS、CPU アーキテクチャ、選択した形式に合わせて決まります。
4. **設定**の自動選択は初期状態でオンです。確認後にダウンロードを開始します。手動インストールが必要なプラグインはブラウザーでダウンロードします。AOSP の新バージョンの通知をクリックし、**「更新して再起動」** を選ぶと、ダウンロードしたパッケージを検証し、購読と設定を保持したまま上書き更新します。自動選択をオフにした場合や対応ファイルがない場合は、リリースページを開けます。
5. **設定**でログイン時の自動起動を有効にすると、Windows ではトレイ、macOS ではメニューバーに常駐します。Linux では XDG 自動起動に対応したデスクトップにログインするとメイン画面が開きます。左上の **AOSP** から規約・ライセンス表記をオフラインで確認できます。
6. **インストール済み**の一覧でプラグインの**アンインストール**ボタンを押し、削除するパスを確認します。先に使用中の DAW を終了してください。購読と同じフォルダ内の他のプラグインは保持され、オフラインや自動選択がオフの場合も利用できます。**購読解除**は購読のみを削除し、導入済みファイルは削除しません。

**旧バージョンから更新する場合**は、先に AOSP を終了してください。Windows では既存の `subscriptions.json` を残してください。旧 Multi-Compressor または J-SONIC-Processor-Suite の購読は、他の購読を維持したまま、重複を避けて 13 件の個別リポジトリに置き換わります。以降はプラグインごとに購読を解除できます。

J-SONIC のプラグインを 2 件以上購読すると、「すべて」ではスイートのカードにまとめて表示されます。「展開」で必要なプラグインにチェックを入れ、「選択内容を確認」でファイルと導入先を確認してから導入します。未選択のプラグインには変更を加えません。検索結果、インストール済みの一覧、更新一覧では個別に表示されます。

## 初期登録プラグインの権利表記

**各プロジェクトは元のライセンスを保持します。** AOSP には購読 URL のみが含まれ、パッケージは配布元リリースから直接ダウンロードされます。

- **[J-SONIC](https://github.com/javelinmaxx/J-SONIC-Processor-Suite/releases/tag/0.8.5)** は J-Sonic Team が開発し、初期状態で 13 種を個別に購読します。権利は各権利者に帰属します。0.8.5 では Windows x64 版と macOS ユニバーサル版が配布されています。
- **[Iriscope](https://hachysu.github.io/iriscope/)**：© 2026 Hachysu。無料クローズドソースソフトウェア。詳細は [EULA](https://github.com/hachysu/iriscope/blob/main/EULA.md) をご覧ください。

## メイン画面

![AOSP メイン画面（日本語）](docs/aosp-main-ja.png)

## コミュニティ

[AOSP の Discord サーバーに参加する](https://discord.gg/g4kdjsuQAr)

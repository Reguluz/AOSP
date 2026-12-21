# AOSP · Alliance of Opensource Sound Plugins

[简体中文](README.md) · [English](README.en.md) · **日本語** · [規約・ライセンス表記](AGREEMENT.md#aosp-プロジェクト規約およびライセンス表記)

AOSP は GitHub・GitLab・Codeberg からオーディオプラグインの更新を追跡し、導入・更新できる軽量マネージャーです。Windows・Linux・macOS の **VST3 / CLAP**、Windows・macOS の **AAX**、macOS の **AUv2** に対応し、簡体字中国語・English・日本語の切り替えと AOSP 本体の自動更新確認を備えています。

## クイックスタート

- **Windows x64**：[GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) から `win-x64.zip` をダウンロードし、書き込み可能なフォルダへ展開して `AOSP.exe` を実行します（.NET ランタイム不要）。
- **macOS（Apple Silicon / Intel）**：[GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) から対応する `macos-*.zip` をダウンロードし、展開した `AOSP.app` を「アプリケーション」へ移動します。未署名ビルドが Gatekeeper に遮られる場合は `xattr -cr /Applications/AOSP.app` を実行してください。
- **Linux（x64 / arm64）**：[GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) から `linux-*.tar.gz` をダウンロード・展開し、`./AOSP` を実行します（.NET 10 SDK で `dotnet run --project src/Aosp.Desktop` から起動することもできます）。

## 使い方

1. **設定 / 環境設定**から表示言語の切り替え、対象フォーマットの選択、導入フォルダの指定ができます（Windows の VST3 初期パスは `C:\Program Files\Common Files\VST3`）。
2. **購読追加**からリポジトリ URL を登録します（同フォルダの `subscriptions.json` を直接編集し **F5** で再読み込みも可能）。**インストール**や**更新**の前に DAW を終了し、完了後にプラグインを再スキャンしてください。
3. AOSP 本体の新バージョンも自動検出し、タイトルバー・トレイ・設定画面でお知らせします。Windows 版はウィンドウを閉じるとトレイに常駐し、右クリックから終了できます。左上の **AOSP** から規約・ライセンス表記をオフラインで確認できます。

## 初期登録プラグインの権利表記

**各プロジェクトは元のライセンスを保持します。** AOSP には購読 URL のみが含まれ、パッケージは配布元リリースから直接ダウンロードされます。

- **[J-Sonic Suite（Multi-Compressor）](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#plugin-collection)**：J-Sonic Team 開発（v0.8.1 に 10 種のプラグインを収録）。権利は各権利者に帰属します。
- **[Iriscope](https://hachysu.github.io/iriscope/)**：© 2026 Hachysu。無料クローズドソースソフトウェア。詳細は [EULA](https://github.com/hachysu/iriscope/blob/main/EULA.md) をご覧ください。

## メイン画面

![AOSP メイン画面（日本語）](docs/aosp-main-ja.png)

## コミュニティ

[AOSP の Discord サーバーに参加する](https://discord.gg/g4kdjsuQAr)

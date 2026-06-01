# 家計簿アプリ (WPF版)

.NET 10 + WPF で構築した Windows ネイティブ家計簿アプリです。

## 機能

| ページ | 説明 |
|--------|------|
| ダッシュボード | 当月の収支サマリー・月次グラフ・支出内訳・予算達成率・最近の取引一覧 |
| 取引管理 | 収入/支出の登録・編集・削除・月別フィルタ |
| カテゴリ管理 | カテゴリの追加・編集・削除・カラー設定 |
| 固定費管理 | 毎月繰り返す収支（固定費・定期収入）の登録・自動反映 |
| 予算管理 | 月次予算・カテゴリ別予算の設定と達成率確認 |
| レポート | 月次・年次の収支レポート表示 |
| カテゴリ分析 | カテゴリ別の支出傾向分析 |
| CSVインポート | 汎用 CSV ファイルからの取引一括取込 |
| Edyインポート | 楽天 Edy 利用明細 CSV からの取引一括取込 |

## 技術スタック

| 領域 | 技術 |
|------|------|
| フレームワーク | .NET 10 / WPF |
| アーキテクチャ | MVVM (CommunityToolkit.Mvvm 8.4.2) |
| チャート | LiveChartsCore.SkiaSharpView.WPF 2.0.4 |
| UI テーマ | MaterialDesignThemes 5.3.2 |
| データベース | SQLite (Microsoft.Data.Sqlite 10.0.8) |
| ビルドターゲット | Windows x64 |

## 開発環境のセットアップ

### 必要なツール

- [Visual Studio 2022](https://visualstudio.microsoft.com/) または [.NET 10 SDK](https://dotnet.microsoft.com/download)
- .NET デスクトップ開発ワークロード

### ビルド・実行

```bash
# Visual Studio の場合
# KakeiboApp.sln を開いて F5 で実行

# CLI の場合
cd KakeiboApp
dotnet run
```

### 発行（自己完結型）

```bash
cd KakeiboApp
dotnet publish -c Release -r win-x64 --self-contained true -o publish_folder
```

発行成果物は `publish_folder/` に出力されます。`KakeiboApp.exe` をそのまま実行できます。

## データの保存先

SQLite データベース (`kakeibo.db`) は実行ファイルと同じディレクトリに自動生成されます。

## ライセンス

MIT

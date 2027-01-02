// ランディングページのコンテンツ定義。
// プロトコル・スクリーンショット・ドキュメントリンクはすべてこの配列が情報源。
// プロトコルは今後も増えるため、個数をうたう文言は書かない。

export type Protocol = {
  name: string;
  models: string;
  port: string;
};

export const protocols: Protocol[] = [
  { name: '三菱 MC Protocol', models: 'Q / iQ-R / iQ-F / QnA', port: '5000' },
  { name: 'オムロン FINS', models: 'CP / CJ / CS（TCP・UDP）', port: '9600' },
  { name: 'キーエンス KV SLMP', models: '3E1 / 4E1', port: '5001' },
  { name: 'Modbus TCP', models: 'サーバ + クライアント', port: '502' },
];

export type Shot = {
  file: string;
  title: string;
  caption: string;
};

// tools/capture-screenshots.mjs が撮影する 5 ページ。ページを増やすときは両方を更新する。
export const screenshots: Shot[] = [
  { file: 'screenshot-dashboard', title: 'ダッシュボード', caption: '複数プロトコル同時稼働と OPC UA 公開状況' },
  { file: 'screenshot-client', title: 'クライアント', caption: '実機と同じ手順で接続・読み書き' },
  { file: 'screenshot-monitor', title: 'デバイスモニタ', caption: '値の自動変化とトレンドグラフ' },
  { file: 'screenshot-logs', title: 'ログ', caption: 'サーバー側リングバッファをライブ検索' },
  { file: 'screenshot-http', title: 'HTTP ランナー', caption: 'OpenAPI から自動生成したエンドポイントをその場で実行' },
];

export type Feature = {
  icon: string;
  name: string;
  detail: string;
};

export const features: Feature[] = [
  { icon: '🔌', name: '複数プロトコル対応', detail: '三菱 MC / オムロン FINS / キーエンス KV SLMP / Modbus TCP。TCP・UDP を並行リッスン' },
  { icon: '🖥️', name: 'Web GUI', detail: 'ダッシュボード・監視・クライアント・ログ・HTTP ランナー・ユーザー管理' },
  { icon: '⚙️', name: 'ヘッドレス運用', detail: '設定 JSON + REST API。CI・Docker・スクリプトから完全制御' },
  { icon: '📈', name: '値の自動変化', detail: 'sine / increment / random / toggle / sequence。ルールは DB に永続化' },
  { icon: '🌐', name: 'OPC UA 公開', detail: '起動中の全デバイスを OPC 30000 / PLCopen アドレス空間へ反映' },
  { icon: '🔐', name: '認証と監査', detail: 'ASP.NET Core Identity + ロール / ポリシー + 監査ログ' },
  { icon: '📦', name: '単一パッケージ', detail: 'シミュレータと接続クライアントを NuGet 1 パッケージに同梱' },
];

// href は Pages ルートからの相対。DocFX 站点は ./reference/ 配下に配信される
// （landing が /api/ に置かれていた時代の href は reference/ に統一済み）。
export type DocLink = {
  href: string;
  name: string;
  desc: string;
};

export const docLinks: DocLink[] = [
  { href: 'reference/index.html', name: 'リファレンス トップ', desc: 'API リファレンスと設計ドキュメントの入口（DocFX）' },
  { href: 'reference/api/UnifiedDeviceSimulator.Core.html', name: 'API ドキュメント', desc: '型・メンバー一覧（DocFX 自動生成）' },
  { href: 'reference/docs/architecture.html', name: 'アーキテクチャと設計方針', desc: '構成・役割・判断基準' },
  { href: 'reference/docs/logging.html', name: 'ログレベルの基準', desc: 'レベル別の使い分けと既定値' },
  { href: 'reference/docs/windows-service.html', name: 'Windows サービス運用', desc: 'MSI による常駐化' },
  { href: 'reference/docs/memory-map.html', name: 'メモリマップの設計', desc: 'アドレス空間の俯瞰ビュー' },
  { href: 'reference/docs/password-recovery.html', name: 'パスワードリセットの設計', desc: 'リストア手段なしの再設定方針' },
  { href: 'reference/docs/compat-matrix.html', name: 'サードパーティ互換マトリクス', desc: '実クライアントとの往復結果' },
  { href: 'reference/SECURITY.html', name: 'セキュリティポリシー', desc: '脆弱性の報告手順と対応範囲' },
  { href: 'https://github.com/n-arc-studio/unified-device-simulator', name: 'GitHub リポジトリ', desc: 'ソース・Issue・リリースノート' },
];

export type Quickstart = {
  tab: string;
  code: string;
};

export const quickstarts: Quickstart[] = [
  { tab: 'Web GUI', code: '# 開発マシーンで起動 → http://localhost:5080/\ndotnet run --project src/UnifiedDeviceSimulator.Web' },
  { tab: 'インストール', code: '# Windows: リリースの .msi を実行（Web GUI + コンソール版同梱）\n# Linux / macOS: tar.gz を展開して実行（.NET 同梱・SDK 不要）\ntar xzf unified-device-simulator-linux-x64.tar.gz && ./uds' },
  { tab: 'コンテナ', code: "docker run -d -p 5080:5080 -e UDS_ADMIN_PASSWORD='Setup-Password-1' \\\n  ghcr.io/n-arc-studio/unified-device-simulator:latest" },
  { tab: 'テストコードから', code: 'dotnet add package UnifiedDeviceSimulator\n\nusing var sim = new MitsubishiMCSimulator(5000);\nsim.Start();' },
];

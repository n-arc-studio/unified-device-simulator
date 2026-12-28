import { HostConfigEditor } from '../components/HostConfigEditor'

/**
 * 設定ファイルタブ (#62)。
 * ヘッドレス設定 simulator.json の編集と、その記載内容のリファレンスだけを扱う。
 * 実行系（CLI ランナー）はクライアントタブにまとめた。
 */
export default function ConfigFile() {
  return (
    <div className="space-y-4">
      <HostConfigEditor />
    </div>
  )
}

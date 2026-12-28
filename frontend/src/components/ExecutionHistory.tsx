import { useCallback, useEffect, useMemo, useState } from 'react'
import { Card } from './ui'
import { useToast } from '../toast-context'
import { useI18n } from '../i18n/locale-context'
import { useAppState } from '../app-context'
import type { ExecutionEntry, ExecutionKind } from '../app-context'
import { api } from '../api/client'
import type { AuditEntryDto } from '../api/types'
/** 種別バッジの色。Read 青 / Write 橙 / CLI 紫 / HTTP 緑。 */
const KIND_CLASS: Record<ExecutionKind, string> = {
  read: 'bg-info/15 text-info',
  write: 'bg-warn/15 text-warn',
  cli: 'bg-violet-400/15 text-violet-300',
  http: 'bg-ok/15 text-ok',
}

const ALL_KINDS: ExecutionKind[] = ['read', 'write', 'cli', 'http']

/** CSV セリフ。引用符と改行・改行コードをエスケープする。 */
function csvCell(value: string): string {
  return `"${value.replace(/"/g, '""')}"`
}

/**
 * 読み書き / CLI / HTTP の実行履歴をまとめて見る共通ビュー (#69)。
 * 履歴そのものは AppStateProvider が持つため、タブを切り替えても消えない。
 * デバイスモニタの周期読み取りはここには現れない（ユーザーが明示的に実行したものだけ）。
 */
export function ExecutionHistory({
  kinds = ALL_KINDS,
  defaultFilter = 'all',
}: {
  kinds?: ExecutionKind[]
  defaultFilter?: ExecutionKind | 'all'
}) {
  const toast = useToast()
  const { t, intl } = useI18n()
  const { executions, clearExecutions } = useAppState()

  const [filter, setFilter] = useState<ExecutionKind | 'all' | 'audit'>(defaultFilter)
  const [openId, setOpenId] = useState<string | null>(null)

  // 監査タブはサーバー側の AuditLogs を使う (#72)。ローカル履歴と違いリロードでも消えない。
  const [auditRows, setAuditRows] = useState<AuditEntryDto[]>([])
  const [auditError, setAuditError] = useState<string | null>(null)

  const loadAudit = useCallback(() => {
    api
      .audit({ take: 500 })
      .then((list) => {
        setAuditRows(list)
        setAuditError(null)
      })
      .catch((e) => setAuditError(e instanceof Error ? e.message : String(e)))
  }, [])

  useEffect(() => {
    if (filter === 'audit') loadAudit()
  }, [filter, loadAudit])

  const scoped = useMemo(() => executions.filter((e) => kinds.includes(e.kind)), [executions, kinds])
  const rows = useMemo(
    () => (filter === 'all' ? scoped : filter === 'audit' ? [] : scoped.filter((e) => e.kind === filter)),
    [scoped, filter],
  )

  const kindLabel = (k: ExecutionKind) => t(`hist.kind.${k}` as 'hist.kind.read')

  const downloadCsv = () => {
    const head = ['startedAt', 'kind', 'target', 'outcome', 'ok', 'durationMs', 'detail', 'output', 'error']
    const lines = [head.map(csvCell).join(',')]
    for (const e of rows) {
      lines.push(
        [
          e.startedAt,
          kindLabel(e.kind),
          e.label,
          e.statusText,
          e.ok ? 'true' : 'false',
          String(e.elapsedMs),
          e.detail ?? '',
          e.output,
          e.errorText,
        ]
          .map(csvCell)
          .join(','),
      )
    }
    // BOM を付けると Excel が UTF-8 として開き、日本語ヘッダが文字化けしない。
    const blob = new Blob([`\uFEFF${lines.join('\r\n')}`], { type: 'text/csv;charset=utf-8' })
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url
    a.download = `execution-history-${new Date().toISOString().slice(0, 19).replace(/[:T]/g, '')}.csv`
    a.click()
    URL.revokeObjectURL(url)
    toast.push(t('hist.toast.csvDownloaded'), 'success')
  }

  const onClear = () => {
    if (window.confirm(t('hist.clearConfirm'))) clearExecutions()
  }

  return (
    <Card
      title={t('hist.title', { n: filter === 'audit' ? auditRows.length : rows.length })}
      actions={
        <>
          <button className="btn btn-ghost" onClick={downloadCsv} disabled={rows.length === 0}>
            {t('hist.csv')}
          </button>
          <button className="btn btn-ghost" onClick={onClear} disabled={scoped.length === 0}>
            {t('hist.clear')}
          </button>
        </>
      }
    >
      <p className="mb-3 text-xs text-slate-500">{filter === 'audit' ? t('audit.desc') : t('hist.desc')}</p>

      <div className="mb-3 flex flex-wrap gap-1" role="group" aria-label={t('hist.filter')}>
        {(['all', ...kinds, 'audit'] as const).map((k) => (
          <button
            key={k}
            type="button"
            aria-pressed={filter === k}
            className={`btn ${filter === k ? 'btn-primary' : 'btn-ghost'}`}
            onClick={() => setFilter(k)}
          >
            {k === 'all' ? t('hist.filterAll') : k === 'audit' ? t('audit.tab') : kindLabel(k)}
          </button>
        ))}
      </div>

      {filter === 'audit' ? (
        <AuditTable rows={auditRows} error={auditError} onRetry={loadAudit} />
      ) : rows.length === 0 ? (
        <p className="rounded-md bg-ink-950 px-3 py-8 text-center font-mono text-[11px] text-slate-500">
          {t('hist.empty')}
        </p>
      ) : (
        <div className="scroll-thin h-[40vh] min-h-[240px] overflow-auto">
          <table className="tbl">
            <thead className="sticky top-0 bg-ink-850">
              <tr>
                <th className="w-24">{t('hist.col.time')}</th>
                <th className="w-20">{t('hist.col.kind')}</th>
                <th>{t('hist.col.target')}</th>
                <th className="w-32">{t('hist.col.outcome')}</th>
                <th className="w-20 text-right">{t('hist.col.duration')}</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((e) => (
                <HistoryRow
                  key={e.id}
                  entry={e}
                  open={openId === e.id}
                  onToggle={() => setOpenId((prev) => (prev === e.id ? null : e.id))}
                  intl={intl}
                  kindLabel={kindLabel(e.kind)}
                />
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  )
}

/**
 * サーバー側監査ログの表 (#72)。`#69` の共有ビューにタブとして組み込んでいるため、
 * ローカル実行履歴と同じカード内に収まる。読み取りのみで、クリア操作は無い（証跡のため）。
 */
function AuditTable({
  rows,
  error,
  onRetry,
}: {
  rows: AuditEntryDto[]
  error: string | null
  onRetry: () => void
}) {
  const { t, intl } = useI18n()

  if (error) {
    return (
      <div role="alert" className="flex flex-wrap items-center justify-between gap-3 rounded-md border border-err/40 bg-err/10 px-4 py-3 text-xs text-err">
        <span className="break-all">{t('audit.failedLoad', { msg: error })}</span>
        <button className="btn btn-ghost" onClick={onRetry}>
          {t('app.retry')}
        </button>
      </div>
    )
  }

  if (rows.length === 0) {
    return <p className="rounded-md bg-ink-950 px-3 py-8 text-center font-mono text-[11px] text-slate-500">{t('common.empty')}</p>
  }

  return (
    <div className="scroll-thin h-[40vh] min-h-[240px] overflow-auto">
      <table className="tbl">
        <thead className="sticky top-0 bg-ink-850">
          <tr>
            <th className="w-24">{t('hist.col.time')}</th>
            <th className="w-24">{t('audit.col.user')}</th>
            <th className="w-44">{t('audit.col.action')}</th>
            <th>{t('hist.col.target')}</th>
            <th className="w-20">{t('hist.col.outcome')}</th>
            <th className="w-28">{t('audit.col.ip')}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((e) => (
            <tr key={e.id} className={e.success ? '' : 'border-l-2 border-err'}>
              <td className="font-mono text-[11px] text-slate-500">
                {new Date(e.timestamp).toLocaleTimeString(intl, { hour12: false })}
              </td>
              <td className="font-mono text-[11px] text-slate-300">{e.userName ?? '—'}</td>
              <td className="truncate font-mono text-[11px] text-slate-300" title={e.action}>
                {e.action}
              </td>
              <td className="max-w-0 truncate font-mono text-[11px] text-slate-400" title={e.detail ?? e.target ?? ''}>
                <span className="block truncate">{[e.target, e.detail].filter(Boolean).join(' · ') || '—'}</span>
              </td>
              <td className={`font-mono text-[11px] ${e.success ? 'text-slate-300' : 'text-err'}`}>
                {e.success ? t('audit.ok') : t('audit.fail')}
              </td>
              <td className="font-mono text-[11px] text-slate-500">{e.remoteIp ?? '—'}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

/** 履歴 1 件 + 展開時の詳細行。失敗行は左ボーダーを赤にする。 */
function HistoryRow({
  entry,
  open,
  onToggle,
  intl,
  kindLabel,
}: {
  entry: ExecutionEntry
  open: boolean
  onToggle: () => void
  intl: string
  kindLabel: string
}) {
  const { t } = useI18n()
  const time = new Date(entry.startedAt).toLocaleTimeString(intl, { hour12: false })
  const output = entry.errorText.trim() !== '' ? entry.errorText : entry.output

  return (
    <>
      <tr
        className={`cursor-pointer ${entry.ok ? '' : 'border-l-2 border-err'}`}
        onClick={onToggle}
        aria-expanded={open}
      >
        <td className="font-mono text-[11px] text-slate-500">{time}</td>
        <td>
          <span className={`badge ${KIND_CLASS[entry.kind]}`}>{kindLabel}</span>
        </td>
        <td className="max-w-0 truncate font-mono text-[11px] text-slate-300">
          <span className="block truncate">{entry.label}</span>
        </td>
        <td className={`font-mono text-[11px] ${entry.ok ? 'text-slate-300' : 'text-err'}`}>{entry.statusText}</td>
        <td className="text-right font-mono text-[11px] text-slate-500">{entry.elapsedMs} ms</td>
      </tr>
      {open && (
        <tr>
          <td colSpan={5} className="bg-ink-950 p-0">
            <div className="space-y-2 p-3">
              {entry.detail && (
                <div>
                  <div className="mb-1 text-[10px] uppercase tracking-widest text-slate-500">{t('hist.detail')}</div>
                  <pre className="scroll-thin max-h-40 overflow-auto font-mono text-[11px] leading-relaxed text-slate-300">
                    {entry.detail}
                  </pre>
                </div>
              )}
              <div>
                <div className="mb-1 text-[10px] uppercase tracking-widest text-slate-500">{t('hist.output')}</div>
                <pre className="scroll-thin max-h-64 overflow-auto font-mono text-[11px] leading-relaxed text-slate-300">
                  {output.trim() === '' ? t('hist.noOutput') : output}
                </pre>
              </div>
            </div>
          </td>
        </tr>
      )}
    </>
  )
}

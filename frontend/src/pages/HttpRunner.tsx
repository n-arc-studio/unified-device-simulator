import { useCallback, useEffect, useMemo, useState } from 'react'
import { Card } from '../components/ui'
import { useToast } from '../toast-context'
import { useAppState } from '../app-context'
import type { ExecutionEntry } from '../app-context'
import { useI18n } from '../i18n/locale-context'
import {
  fetchOpenApiDoc,
  httpMethods,
  parameterInputKind,
  requestBodyTemplate,
  toEndpointList,
  OPENAPI_DOC_URL,
} from '../api/openapi'
import type { HttpEndpoint, HttpMethod, OpenApiDocument, OpenApiParameter } from '../api/openapi'

/** 送信結果。fetch が例外を投げた場合は status = 0。 */
interface RunResult {
  status: number
  statusText: string
  elapsedMs: number
  sizeBytes: number
  body: string
  contentType: string
  error: string | null
}

function statusClass(status: number): string {
  if (status >= 200 && status < 300) return 'bg-ok/15 text-ok'
  if (status >= 400 && status < 500) return 'bg-warn/15 text-warn'
  return 'bg-err/15 text-err'
}

function formatBytes(n: number, intl: string): string {
  return new Intl.NumberFormat(intl, { maximumFractionDigits: 1 }).format(n / 1024) + ' KB'
}

function prettyJson(text: string): string {
  try {
    return JSON.stringify(JSON.parse(text), null, 2)
  } catch {
    return text
  }
}

/**
 * REST API を GUI から実行するコンソール (#65)。
 * 一覧はサーバーが公開する OpenAPI 文書から作るため、エンドポイントを増やせば自動で現れる。
 */
export default function HttpRunner() {
  const toast = useToast()
  const { t, intl } = useI18n()
  const { executions, pushExecution, clearExecutions } = useAppState()

  const [doc, setDoc] = useState<OpenApiDocument | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)

  const [method, setMethod] = useState<HttpMethod>('get')
  const [endpointKey, setEndpointKey] = useState('')
  const [values, setValues] = useState<Record<string, string>>({})
  const [bodyByEndpoint, setBodyByEndpoint] = useState<Record<string, string>>({})
  const [sending, setSending] = useState(false)
  const [result, setResult] = useState<RunResult | null>(null)

  const load = useCallback((force: boolean) => {
    // 初回は loading の初期値が true なので、同期 setState を避けるため force のときだけ立てる。
    if (force) setLoading(true)
    fetchOpenApiDoc(force).then(
      (d) => {
        setDoc(d)
        setLoadError(null)
        setLoading(false)
      },
      (e: unknown) => {
        setDoc(null)
        setLoadError(e instanceof Error ? e.message : String(e))
        setLoading(false)
      },
    )
  }, [])

  useEffect(() => {
    // load は async。setState は fetch 完了後に行うので同期レンダリングは発生しない。
    // oxlint-disable-next-line react/set-state-in-effect
    load(false)
  }, [load])

  const endpoints = useMemo(() => (doc ? toEndpointList(doc) : []), [doc])

  // メソッドで絞り込んだ一覧。選択中のエンドポイントが除外される場合は先頭へ寄せる。
  const scoped = useMemo(() => endpoints.filter((e) => e.method === method), [endpoints, method])
  const selected: HttpEndpoint | undefined = scoped.find((e) => e.key === endpointKey) ?? scoped[0]

  const selectEndpoint = (key: string) => {
    setEndpointKey(key)
    setValues({})
    setResult(null)
  }

  const bodyTemplate = useMemo(
    () => (doc && selected?.hasBody ? requestBodyTemplate(doc, selected) : ''),
    [doc, selected],
  )
  const body = selected ? (bodyByEndpoint[selected.key] ?? bodyTemplate) : ''

  const missingRequired = useMemo(() => {
    if (!selected) return []
    return selected.parameters
      .filter((p) => p.required && (values[p.name] ?? '').trim() === '')
      .map((p) => p.name)
  }, [selected, values])

  const requestUrl = useMemo(() => {
    if (!selected) return ''
    let url = selected.path
    for (const p of selected.parameters.filter((x) => x.in === 'path')) {
      url = url.replace(`{${p.name}}`, encodeURIComponent(values[p.name] ?? ''))
    }
    const qs = selected.parameters
      .filter((p) => p.in === 'query' && (values[p.name] ?? '').trim() !== '')
      .map((p) => `${encodeURIComponent(p.name)}=${encodeURIComponent(values[p.name] ?? '')}`)
    return qs.length > 0 ? `${url}?${qs.join('&')}` : url
  }, [selected, values])

  const send = async () => {
    if (!selected) return
    setSending(true)
    const startedAt = performance.now()
    try {
      const res = await fetch(requestUrl, {
        method: selected.method.toUpperCase(),
        headers: {
          Accept: 'application/json',
          ...(selected.hasBody && body.trim() !== '' ? { 'Content-Type': 'application/json' } : {}),
        },
        body: selected.hasBody && body.trim() !== '' ? body : undefined,
      })
      const text = await res.text()
      const elapsedMs = Math.round(performance.now() - startedAt)
      const next: RunResult = {
        status: res.status,
        statusText: res.statusText,
        elapsedMs,
        sizeBytes: new TextEncoder().encode(text).length,
        body: text,
        contentType: res.headers.get('content-type') ?? '',
        error: null,
      }
      setResult(next)
      pushExecution({
        kind: 'http',
        label: `${selected.method.toUpperCase()} ${requestUrl}`,
        exitCode: res.status,
        statusText: `${res.status} ${res.statusText}`.trim(),
        ok: res.ok,
        elapsedMs,
        output: text,
        errorText: res.ok ? '' : text,
      })
    } catch (e) {
      const msg = e instanceof Error ? e.message : String(e)
      const next: RunResult = {
        status: 0,
        statusText: '',
        elapsedMs: Math.round(performance.now() - startedAt),
        sizeBytes: 0,
        body: '',
        contentType: '',
        error: msg,
      }
      setResult(next)
      pushExecution({
        kind: 'http',
        label: `${selected.method.toUpperCase()} ${requestUrl}`,
        exitCode: null,
        statusText: 'error',
        ok: false,
        elapsedMs: next.elapsedMs,
        output: '',
        errorText: msg,
      })
    } finally {
      setSending(false)
    }
  }

  const copyResponse = async () => {
    if (!result) return
    try {
      await navigator.clipboard.writeText(result.body)
      toast.push(t('common.copied'), 'info')
    } catch {
      toast.push(t('http.toast.copyFailed'), 'error')
    }
  }

  const httpHistory = useMemo(() => executions.filter((e) => e.kind === 'http'), [executions])

  if (loading) {
    return (
      <Card title={t('http.title')}>
        <p className="py-10 text-center text-xs text-slate-500">{t('common.loading')}</p>
      </Card>
    )
  }

  if (loadError || !doc) {
    return (
      <Card title={t('http.title')}>
        <div role="alert" className="rounded-md border border-err/40 bg-err/10 px-4 py-3 text-sm text-err">
          <p className="font-medium">{t('http.loadFailed')}</p>
          <p className="mt-1 break-all font-mono text-[11px]">{loadError}</p>
        </div>
        <button className="btn btn-ghost mt-3" onClick={() => load(true)}>
          {t('http.retry')}
        </button>
      </Card>
    )
  }

  return (
    <div className="space-y-4">
      <Card
        title={t('http.title')}
        actions={
          <button className="btn btn-ghost" onClick={() => load(true)} title={t('http.reload')}>
            {t('http.reload')}
          </button>
        }
      >
        <p className="mb-3 text-xs text-slate-500">{t('http.desc')}</p>

        <div className="flex flex-wrap items-end gap-2">
          <label className="text-xs text-slate-400">
            {t('http.method')}
            <select
              className="field mt-1 w-28 font-mono"
              value={method}
              onChange={(e) => {
                setMethod(e.target.value as HttpMethod)
                setEndpointKey('')
                setResult(null)
              }}
            >
              {httpMethods.map((m) => (
                <option key={m} value={m}>
                  {m.toUpperCase()}
                </option>
              ))}
            </select>
          </label>

          <label className="min-w-0 flex-1 text-xs text-slate-400">
            {t('http.endpoint')}
            <select
              className="field mt-1 w-full font-mono"
              value={selected?.key ?? ''}
              onChange={(e) => selectEndpoint(e.target.value)}
            >
              {scoped.map((e) => (
                <option key={e.key} value={e.key}>
                  {e.path}
                  {e.summary ? ` — ${e.summary}` : ''}
                </option>
              ))}
            </select>
          </label>

          <button
            className="btn btn-primary"
            onClick={() => void send()}
            disabled={sending || !selected || missingRequired.length > 0}
            title={missingRequired.length > 0 ? t('http.required', { names: missingRequired.join(', ') }) : undefined}
          >
            {sending && <span className="spinner" aria-hidden="true" />}
            {t('http.send')}
          </button>
        </div>

        <div className="mt-3 rounded-md border border-line bg-ink-900 p-3">
          <div className="mb-1 text-[11px] uppercase tracking-widest text-slate-500">{t('http.request')}</div>
          <code className="block break-all font-mono text-xs text-accent-400">
            {selected ? `${selected.method.toUpperCase()} ${requestUrl}` : ''}
          </code>
          <div className="mt-1 font-mono text-[11px] text-slate-500">
            {t('http.count', { n: endpoints.length })} · {OPENAPI_DOC_URL}
          </div>
        </div>

        {selected && selected.parameters.length > 0 && (
          <div className="mt-4">
            <div className="mb-2 text-[11px] uppercase tracking-widest text-slate-500">{t('http.parameters')}</div>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3">
              {selected.parameters.map((p) => (
                <ParamField
                  key={`${p.in}:${p.name}`}
                  param={p}
                  value={values[p.name] ?? ''}
                  onChange={(v) => setValues((prev) => ({ ...prev, [p.name]: v }))}
                />
              ))}
            </div>
          </div>
        )}

        {selected?.hasBody && (
          <div className="mt-4">
            <div className="mb-2 flex items-center justify-between">
              <span className="text-[11px] uppercase tracking-widest text-slate-500">{t('http.body')}</span>
              <button className="btn btn-ghost" onClick={() => setBodyByEndpoint((prev) => ({ ...prev, [selected.key]: bodyTemplate }))}>
                {t('http.bodyReset')}
              </button>
            </div>
            <textarea
              className="field scroll-thin h-48 w-full font-mono text-[11px] leading-relaxed"
              spellCheck={false}
              value={body}
              onChange={(e) => setBodyByEndpoint((prev) => ({ ...prev, [selected.key]: e.target.value }))}
              aria-label={t('http.body')}
            />
          </div>
        )}

        {result && (
          <div className="mt-4">
            <div className="flex flex-wrap items-center gap-2">
              <span className={`badge ${statusClass(result.status)}`}>
                {result.status === 0 ? t('http.networkError') : `${result.status} ${result.statusText}`.trim()}
              </span>
              <span className="font-mono text-[11px] text-slate-500">{result.elapsedMs} ms</span>
              <span className="font-mono text-[11px] text-slate-500">{formatBytes(result.sizeBytes, intl)}</span>
              <span className="font-mono text-[11px] text-slate-500">{result.contentType || '—'}</span>
              <button className="btn btn-ghost ml-auto" onClick={() => void copyResponse()}>
                {t('common.copy')}
              </button>
            </div>
            <pre className="scroll-thin mt-2 max-h-96 overflow-auto rounded-md border border-line bg-ink-950 p-3 font-mono text-[11px] leading-relaxed text-slate-300">
              {result.error
                ? result.error
                : result.body.trim() === ''
                  ? t('http.emptyBody')
                  : result.contentType.includes('json')
                    ? prettyJson(result.body)
                    : result.body}
            </pre>
          </div>
        )}
      </Card>

      <Card
        title={t('http.history')}
        actions={
          <button className="btn btn-ghost" onClick={clearExecutions} disabled={httpHistory.length === 0}>
            {t('http.historyClear')}
          </button>
        }
      >
        {httpHistory.length === 0 ? (
          <p className="rounded-md bg-ink-950 px-3 py-6 text-center font-mono text-[11px] text-slate-500">
            {t('http.historyEmpty')}
          </p>
        ) : (
          <ul className="scroll-thin max-h-96 space-y-2 overflow-auto">
            {httpHistory.map((e) => (
              <HttpHistoryRow key={e.id} entry={e} intl={intl} />
            ))}
          </ul>
        )}
      </Card>
    </div>
  )
}

/** パラメータ 1 件分の入力欄。スキーマからセレクト / 数値 / チェックボックスを選ぶ。 */
function ParamField({
  param,
  value,
  onChange,
}: {
  param: OpenApiParameter
  value: string
  onChange: (v: string) => void
}) {
  const { t } = useI18n()
  const kind = parameterInputKind(param.schema)
  const id = `http-p-${param.in}-${param.name}`
  const hint = `${param.in}${param.required ? ` · ${t('http.requiredMark')}` : ''}`

  return (
    <label className="block text-xs text-slate-400" htmlFor={id}>
      <span className="font-mono">
        {param.name}
        <span className="ml-2 text-[10px] text-slate-500">{hint}</span>
      </span>
      {kind === 'select' ? (
        <select id={id} className="field mt-1 w-full" value={value} onChange={(e) => onChange(e.target.value)}>
          <option value="">—</option>
          {(param.schema?.enum ?? []).map((v) => (
            <option key={String(v)} value={String(v)}>
              {String(v)}
            </option>
          ))}
        </select>
      ) : kind === 'boolean' ? (
        <span className="mt-2 block">
          <input
            id={id}
            type="checkbox"
            className="accent-cyan-500"
            checked={value === 'true'}
            onChange={(e) => onChange(e.target.checked ? 'true' : 'false')}
          />
        </span>
      ) : (
        <input
          id={id}
          className="field mt-1 w-full font-mono"
          inputMode={kind === 'number' ? 'numeric' : undefined}
          value={value}
          placeholder={param.description ?? ''}
          onChange={(e) => onChange(e.target.value)}
        />
      )}
    </label>
  )
}

/** HTTP 実行履歴 1 件。行をクリックするとレスポンスを開閉する。 */
function HttpHistoryRow({ entry, intl }: { entry: ExecutionEntry; intl: string }) {
  const { t } = useI18n()
  const [open, setOpen] = useState(false)
  const time = new Date(entry.startedAt).toLocaleTimeString(intl, { hour12: false })
  const status = typeof entry.exitCode === 'number' ? entry.exitCode : 0

  return (
    <li className="rounded-md border border-line bg-ink-950">
      <button
        className="flex w-full items-center gap-2 px-3 py-2 text-left"
        onClick={() => setOpen((v) => !v)}
        aria-expanded={open}
      >
        <span className={`badge shrink-0 ${statusClass(status)}`}>{entry.statusText}</span>
        <span className="shrink-0 font-mono text-[11px] text-slate-500">{time}</span>
        <span className="shrink-0 font-mono text-[11px] text-slate-500">{entry.elapsedMs} ms</span>
        <code className="min-w-0 flex-1 truncate font-mono text-[11px] text-slate-300">{entry.label}</code>
        <span aria-hidden="true" className="text-slate-500">
          {open ? '▾' : '▸'}
        </span>
      </button>
      {open && (
        <pre className="scroll-thin max-h-56 overflow-auto border-t border-line p-3 font-mono text-[11px] leading-relaxed text-slate-300">
          {(open ? entry.output : '').trim() === '' ? t('http.emptyBody') : entry.output}
        </pre>
      )}
    </li>
  )
}

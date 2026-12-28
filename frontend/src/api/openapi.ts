/**
 * OpenAPI 文書（`GET /openapi/v1.json`）の取得と、HTTP ランナー用の最小限の変換 (#65)。
 *
 * `api/client.ts` の `request<T>` は `/api` プレフィックス前提のため、
 * 文書 URL はそこを通さず相対パスで直接取得する。
 */

/** OpenAPI 3 のスキーマ（必要なフィールドのみ）。 */
export interface OpenApiSchema {
  type?: string
  format?: string
  enum?: unknown[]
  items?: OpenApiSchema
  properties?: Record<string, OpenApiSchema>
  additionalProperties?: OpenApiSchema | boolean
  required?: string[]
  $ref?: string
  default?: unknown
  example?: unknown
  oneOf?: OpenApiSchema[]
  anyOf?: OpenApiSchema[]
}

/** OpenAPI のパラメータ定義。 */
export interface OpenApiParameter {
  name: string
  in: 'path' | 'query' | 'header' | 'cookie'
  required?: boolean
  description?: string
  schema?: OpenApiSchema
}

/** OpenAPI のオペレーション定義。 */
export interface OpenApiOperation {
  summary?: string
  description?: string
  tags?: string[]
  parameters?: OpenApiParameter[]
  requestBody?: {
    required?: boolean
    content?: Record<string, { schema?: OpenApiSchema }>
  }
}

/** OpenAPI のパス 1 件。メソッド名でオペレーションを引く。 */
export type OpenApiPathItem = Partial<Record<HttpMethod, OpenApiOperation>>

/** OpenAPI 文書全体。 */
export interface OpenApiDocument {
  paths?: Record<string, OpenApiPathItem>
  components?: { schemas?: Record<string, OpenApiSchema> }
}

export const httpMethods = ['get', 'post', 'put', 'patch', 'delete'] as const
export type HttpMethod = (typeof httpMethods)[number]

/** HTTP ランナーが選択するエンドポイント 1 件。 */
export interface HttpEndpoint {
  /** `GET /api/logs` 形式の一意識子 */
  key: string
  method: HttpMethod
  path: string
  summary: string
  tags: string[]
  parameters: OpenApiParameter[]
  /** リクエストボディを受け付けるか */
  hasBody: boolean
}

/** OpenAPI 文書の URL。`/api` を通さない (#65)。 */
export const OPENAPI_DOC_URL = '/openapi/v1.json'

let cached: OpenApiDocument | null = null

/**
 * OpenAPI 文書を取得する。セッション中はキャッシュを返し、`force` で再取得する。
 */
export async function fetchOpenApiDoc(force = false): Promise<OpenApiDocument> {
  if (cached && !force) return cached

  const res = await fetch(OPENAPI_DOC_URL, { headers: { Accept: 'application/json' } })
  if (!res.ok) {
    throw new Error(`${res.status} ${res.statusText}`)
  }

  const doc = (await res.json()) as OpenApiDocument
  cached = doc
  return doc
}

/** `paths` をメソッド付きの平坦な一覧へ変換する。 */
export function toEndpointList(doc: OpenApiDocument): HttpEndpoint[] {
  const out: HttpEndpoint[] = []
  for (const [path, item] of Object.entries(doc.paths ?? {})) {
    for (const method of httpMethods) {
      const op = item[method]
      if (!op) continue
      out.push({
        key: `${method.toUpperCase()} ${path}`,
        method,
        path,
        summary: op.summary ?? '',
        tags: op.tags ?? [],
        parameters: op.parameters ?? [],
        hasBody: op.requestBody?.content !== undefined,
      })
    }
  }
  return out.sort((a, b) => a.key.localeCompare(b.key))
}

/** `$ref` をたどってスキーマを解決する。同一参照のループは null で止める。 */
function resolve(doc: OpenApiDocument, schema: OpenApiSchema | undefined, seen: Set<string>): OpenApiSchema | null {
  if (!schema) return null
  if (!schema.$ref) return schema
  const ref = schema.$ref
  if (seen.has(ref)) return null
  seen.add(ref)
  const name = ref.split('/').pop()
  if (!name) return null
  return resolve(doc, doc.components?.schemas?.[name], seen)
}

function defaultValue(doc: OpenApiDocument, schema: OpenApiSchema | undefined, depth: number, seen: Set<string>): unknown {
  const s = resolve(doc, schema, seen)
  if (!s) return null
  if (s.example !== undefined) return s.example
  if (s.default !== undefined) return s.default
  if (s.enum && s.enum.length > 0) return s.enum[0]

  if (s.type === 'object' || s.properties) {
    if (depth <= 0) return {}
    const obj: Record<string, unknown> = {}
    for (const [name, prop] of Object.entries(s.properties ?? {})) {
      obj[name] = defaultValue(doc, prop, depth - 1, seen)
    }
    return obj
  }

  if (s.type === 'array') {
    if (depth <= 0) return []
    const inner = defaultValue(doc, s.items, depth - 1, seen)
    return inner === null ? [] : [inner]
  }

  switch (s.type) {
    case 'integer':
    case 'number':
      return 0
    case 'boolean':
      return false
    case 'string':
      return ''
    default:
      return null
  }
}

/**
 * リクエストボディの初期値テンプレートを JSON 文字列で生成する。
 * `{ }` から書かせないため、スキーマから推定した雛形を返す (#65)。
 */
export function requestBodyTemplate(doc: OpenApiDocument, endpoint: HttpEndpoint): string {
  const content = doc.paths?.[endpoint.path]?.[endpoint.method]?.requestBody?.content
  if (!content) return ''
  const media = content['application/json'] ?? content['text/plain'] ?? Object.values(content)[0]
  const value = defaultValue(doc, media?.schema, 3, new Set<string>())
  if (value === null || value === undefined) return ''
  return JSON.stringify(value, null, 2)
}

/** パラメータの入力欄タイプ。`boolean` / `number` / `select` / `text` を返す。 */
export function parameterInputKind(schema: OpenApiSchema | undefined): 'boolean' | 'number' | 'select' | 'text' {
  if (!schema) return 'text'
  if (schema.enum && schema.enum.length > 0) return 'select'
  if (schema.type === 'boolean') return 'boolean'
  // int64 は JS の数値範囲を超えるため、文字列のまま渡す (#65)。
  if ((schema.type === 'integer' || schema.type === 'number') && schema.format !== 'int64') return 'number'
  return 'text'
}

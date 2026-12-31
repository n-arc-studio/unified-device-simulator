// OPC UA 公開層のサードパーティ互換テスト (#151)。
// UaExpert の自動化可能な部分 (接続 / アドレス空間 Browse / ノード数整合 /
// 購読通知 / 書込往復) を node-opcua で代替する。
// 証明書初回信頼 GUI とセキュリティポリシー接続は対象外 (docs/compat-matrix.md)。
//
// 実行: UDS_COMPAT_BASE=http://127.0.0.1:15080 npm test
//       (node --test 経由。compat の docker-compose.stack が起動済みであること)
//
// pytest 側の strict xfail と同様、既知の不適合は xfails() で「失敗することが
// 期待値」になる。直れば XPASS として失敗し、直った事実を合図する。

import test from "node:test";
import assert from "node:assert/strict";

import nodeopcua from "node-opcua";

const { AttributeIds, MessageSecurityMode, SecurityPolicy, TimestampsToReturn } = nodeopcua;

const BASE = (process.env.UDS_COMPAT_BASE ?? "http://127.0.0.1:15080").replace(/\/$/, "");
const OPCUA_URL = process.env.UDS_COMPAT_OPCUA_URL ?? "opc.tcp://127.0.0.1:14840";
const USER = process.env.UDS_ADMIN_USER ?? "admin";
const PASSWORD = process.env.UDS_ADMIN_PASSWORD ?? "Compat!Test1";

/** strict xfail: fn が失敗すれば pass、成功すれば「もう直った」合図として失敗する。 */
function xfails(t, reason) {
  return async (fn) => {
    try {
      await fn();
    } catch (err) {
      t.diagnostic(`XFAIL (既知): ${err.message}`);
      return;
    }
    assert.fail(`XPASS: 既知の不適合が解消された (${reason}) — xfail を外して正式テストへ`);
  };
}

// ------------------------------------------------------------------ REST --

class Rest {
  constructor(base) {
    this.base = base;
    this.cookie = null;
  }
  async call(method, path, body) {
    const res = await fetch(this.base + path, {
      method,
      headers: {
        "content-type": "application/json",
        ...(this.cookie ? { cookie: this.cookie } : {}),
      },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    for (const c of res.headers.getSetCookie?.() ?? []) {
      const pair = c.split(";")[0];
      const map = new Map(
        this.cookie ? this.cookie.split("; ").map((p) => [p.split("=")[0], p]) : [],
      );
      map.set(pair.split("=")[0], pair);
      this.cookie = [...map.values()].join("; ");
    }
    if (!res.ok) throw new Error(`${method} ${path} -> ${res.status}: ${await res.text()}`);
    const text = await res.text();
    return text ? JSON.parse(text) : null;
  }
  login() {
    return this.call("POST", "/api/auth/login", { userName: USER, password: PASSWORD });
  }
}

const rest = new Rest(BASE);

const MELSEC_PORT = Number(process.env.UDS_COMPAT_MELSEC_PORT ?? 14999);

/** pytest 側 (uds_rest.ensure_simulator) と同じ手順で検証対象を起動する。 */
async function ensureMelsec() {
  const find = () =>
    rest.call("GET", "/api/simulators").then((sims) =>
      sims.find((s) => s.protocol === "mitsubishi" && s.tcp === MELSEC_PORT));
  let sim = await find();
  if (!sim) {
    await rest.call("POST", "/api/simulators", { protocol: "mitsubishi", tcp: MELSEC_PORT });
    for (let i = 0; i < 40 && !sim; i++) {
      await new Promise((r) => setTimeout(r, 250));
      sim = await find();
    }
  }
  assert.ok(sim, `mitsubishi シミュレータ (tcp ${MELSEC_PORT}) を起動できない`);
  return sim.id;
}

// ------------------------------------------------------------- fixture 群 --

let context; // { simId, opcuaStatus }

test.before(async () => {
  await rest.login();

  // OPC UA をコンテナ外 (ホスト 14840) から見えるようにする:
  // バインドを全アドレス化し、オラクルクライアントは MessageSecurityMode.None で
  // 接続するため allowInsecure を明示有効化、書込往復検証のため writeAccess も可 (#86)。
  const status = await rest.call("PUT", "/api/opcua", {
    enabled: true,
    port: 4840,
    range: 10,
    bindAddress: "0.0.0.0",
    writeAccess: true,
    allowInsecure: true,
  });
  assert.equal(status.running, true, `OPC UA が起動していない: ${status.error}`);

  context = { simId: await ensureMelsec(), opcuaStatus: status };
});

async function newSession(t) {
  const client = nodeopcua.OPCUAClient.create({
    endpointMustExist: false,
    connectionStrategy: { maxRetry: 1 },
  });
  await client.connect(OPCUA_URL);
  t.after(() => client.disconnect());
  const session = await client.createSession({
    securityMode: MessageSecurityMode.None,
    securityPolicy: SecurityPolicy.None,
  });
  t.after(() => session.close());
  return session;
}

// -------------------------------------------------------- 接続 / Browse --

test("接続とノード数整合", async (t) => {
  const session = await newSession(t);

  // このサーバ実装は BrowseName を空で返すため、文字列 NodeId の最終 segment で辿る。
  async function childByName(parentId, nameTail) {
    const refs = await session.browse({ nodeId: parentId, browseDirection: "Forward" });
    for (const ref of refs.references) {
      const id = ref.nodeId.toString();
      const last = id.includes("/")
        ? id.slice(id.lastIndexOf("/") + 1)
        : id.replace(/^ns=\d+;s=/, "");
      if (last === nameTail) return ref.nodeId;
    }
    return undefined;
  }

  const deviceSet = await childByName("i=85", "DeviceSet"); // Objects
  assert.ok(deviceSet, "Objects/DeviceSet が無い (#47 の公開構造が壊れた可能性)");
  const config = await childByName(deviceSet, "SimulatorConfiguration");
  const resources = config && (await childByName(config, "Resources"));
  const simFolder = resources && (await childByName(resources, context.simId));
  assert.ok(simFolder, `公開済みシミュレータフォルダ ${context.simId} が無い`);
  const globalVars = await childByName(simFolder, "GlobalVars");
  assert.ok(globalVars, "GlobalVars が無い");

  // ノード数整合: デバイスノード "<TYPE><addr>" を種別ごとに range と照合する。
  // (Tasks / Programs / HasTypeDefinition 等のメタ参照は対象外)
  const browse = await session.browse({ nodeId: globalVars, browseDirection: "Forward" });
  const perType = new Map();
  let deviceNodes = 0;
  for (const ref of browse.references) {
    const id = ref.nodeId.toString().replace(/^ns=\d+;s=/, "");
    if (!id.startsWith(`${context.simId}/`)) continue;
    const m = id.slice(context.simId.length + 1).match(/^([A-Z]+)(\d+)$/);
    if (!m) continue;
    deviceNodes += 1;
    perType.set(m[1], (perType.get(m[1]) ?? 0) + 1);
  }
  assert.ok(deviceNodes > 0, "デバイスノードが 1 つも公開されていない");
  const range = context.opcuaStatus.range;
  for (const [type, count] of perType) {
    assert.equal(count, range, `デバイス種 ${type} のノード数 ${count} が range ${range} と不一致`);
  }
  t.diagnostic(`ノード数整合 OK: ${perType.size} 種 × range ${range} = ${deviceNodes}`);
});

// ------------------------------------------------------------------ 購読 --

test("購読: REST 書き込みが monitored item に通知されるか", async (t) => {
  const xfail = xfails(t, "UDS の MonitoredItem が OnReadValue を再サンプリングしない");
  await xfail(async () => {
    const session = await newSession(t);
    const d5 = nodeopcua.coerceNodeId(`ns=2;s=${context.simId}/D5`);

    // 購読開始前の初期値
    await rest.call("PUT", `/api/devices/${context.simId}/D/5?size=1`, { bytes: [0x00, 0x09] });

    // node-opcua 2.159 の createSubscription2 は publishingEnabled を false で
    // 初期化し自動では有効化しない (client_subscription_impl.js) ので明示指定する。
    const subscription = await new Promise((resolve, reject) =>
      session.createSubscription2(
        {
          requestedPublishingInterval: 200,
          requestedLifetimeCount: 100,
          requestedMaxKeepAliveCount: 10,
          publishingEnabled: true,
        },
        (err, sub) => (err ? reject(err) : resolve(sub)),
      ));
    t.after(() => subscription.terminate());
    const monitored = await subscription.monitor(
      { nodeId: d5, attributeId: AttributeIds.Value },
      { samplingInterval: 200, discardOldest: true, queueSize: 1 },
      TimestampsToReturn.Both,
    );

    const restValue = 0x2468;
    const changed = new Promise((resolve, reject) => {
      const timer = setTimeout(
        () => reject(new Error("REST 書き込みの購読通知が 5s 来ない (初期値のみ配信)")),
        5000,
      );
      monitored.on("changed", (dataValue) => {
        if (dataValue?.value?.value === restValue) {
          clearTimeout(timer);
          resolve();
        }
      });
    });
    await rest.call(
      "PUT",
      `/api/devices/${context.simId}/D/5?size=1`,
      { bytes: [restValue & 0xff, (restValue >> 8) & 0xff] },
    );
    await changed;
  });
});

// -------------------------------------------------------------- 書込往復 --

/** session.write を Promise 化 (#154) 。 */
function write(session, opts) {
  return new Promise((resolve, reject) =>
    session.write(opts, (err, statusCode) => (err ? reject(err) : resolve(statusCode))));
}

// node-opcua 2.x の Variant オプションは `dataType` (#154 で判明した罠:
// `valueType` は黙って受け付けられ Null Variant が届く。サーバ側は #154 で
// null を BadTypeMismatch にしたが、クライアント側も正しいキーで書く)。
const WORD = 0x1357;

test("書込往復: OPC UA 書き込みが REST 正典に反映される", async (t) => {
  const session = await newSession(t);

  // ワードノード (D5): little-endian で正典へ到達すること。
  const d5 = nodeopcua.coerceNodeId(`ns=2;s=${context.simId}/D5`);
  const w = await write(session, {
    nodeId: d5,
    attributeId: AttributeIds.Value,
    value: { value: { dataType: "UInt16", value: WORD } },
  });
  assert.equal(w.isGood(), true, `OPC UA 書き込みが失敗: ${w.toString()}`);

  const readback = await rest.call("GET", `/api/devices/${context.simId}/D/5?size=1`);
  const wordLE = readback.bytes[0] | (readback.bytes[1] << 8);
  assert.equal(wordLE, WORD, `REST 正典への反映が不正: ${JSON.stringify(readback)}`);

  // ビットノード (M0): #154 受け入れ条件。true 書き込みでビットが立つこと。
  const m0 = nodeopcua.coerceNodeId(`ns=2;s=${context.simId}/M0`);
  const wb = await write(session, {
    nodeId: m0,
    attributeId: AttributeIds.Value,
    value: { value: { dataType: "Boolean", value: true } },
  });
  assert.equal(wb.isGood(), true, `ビット書き込みが失敗: ${wb.toString()}`);

  const bitBack = await rest.call("GET", `/api/devices/${context.simId}/M/0?size=1`);
  assert.notEqual(bitBack.bytes[0], 0, `ビットが立っていない: ${JSON.stringify(bitBack)}`);
});

// ------------------------------------------------- 不正書き込みの拒否 --

test("正典に到達できない書き込みは Good を返さない (#154)", async (t) => {
  const session = await newSession(t);
  const d7 = nodeopcua.coerceNodeId(`ns=2;s=${context.simId}/D7`);

  // 事前状態を固定 (D7=0x0100) して、拒否後に不変であることを確認できるようにする。
  const seed = await write(session, {
    nodeId: d7,
    attributeId: AttributeIds.Value,
    value: { value: { dataType: "UInt16", value: 0x0100 } },
  });
  assert.equal(seed.isGood(), true, `前提の書き込みが失敗: ${seed.toString()}`);

  // null Variant: 黙って 0 に化けてはならない。
  const nullWrite = await write(session, {
    nodeId: d7,
    attributeId: AttributeIds.Value,
    value: { value: { dataType: "Null", value: null } },
  });
  assert.equal(nullWrite.isGood(), false, `null 書き込みが ${nullWrite.toString()} を返した`);

  // 型違い (Double): 丸めて通してはならない。
  const badType = await write(session, {
    nodeId: d7,
    attributeId: AttributeIds.Value,
    value: { value: { dataType: "Double", value: 1.5 } },
  });
  assert.equal(badType.isGood(), false, `Double 書き込みが ${badType.toString()} を返した`);

  const after = await rest.call("GET", `/api/devices/${context.simId}/D/7?size=1`);
  const wordLE = after.bytes[0] | (after.bytes[1] << 8);
  assert.equal(wordLE, 0x0100, `拒否されるはずの書き込みが正典へ到達した: ${JSON.stringify(after)}`);
});

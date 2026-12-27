import { L, type LText } from '../i18n/locale-context'

/** 表セルは二言語ペアでも素の文字列（コード・ポート番号など言語非依存の値）でも書ける */
export type ManualCell = LText | string

export type ManualBlock =
  | { kind: 'p'; text: LText }
  | { kind: 'h3'; text: LText }
  | { kind: 'ul'; items: LText[] }
  | { kind: 'ol'; items: LText[] }
  | { kind: 'code'; text: string }
  | { kind: 'note'; text: LText }
  | { kind: 'table'; head: ManualCell[]; rows: ManualCell[][] }

export interface ManualSection {
  id: string
  icon: string
  title: LText
  blocks: ManualBlock[]
}

/** 説明書の最終更新日（表示用） */
export const manualUpdatedAt = '2026-12-26'

export const manualSections: ManualSection[] = [
  {
    id: 'overview',
    icon: '◈',
    title: L('はじめに', 'Overview'),
    blocks: [
      {
        kind: 'p',
        text: L(
          'Unified Device Simulator は、実機なしで PLC 通信を検証するための統合シミュレータです。三菱 Q / iQ シリーズ（MC プロトコル）とオムロン CS / CJ / CP / NJ / NX シリーズ（FINS プロトコル）を同一のアプリから起動・操作できます。',
          'Unified Device Simulator lets you validate PLC communication without real hardware. It runs Mitsubishi Q / iQ series (MC protocol) and Omron CS / CJ / CP / NJ / NX series (FINS protocol) simulators from a single application.',
        ),
      },
      {
        kind: 'p',
        text: L(
          'このアプリでは、シミュレータの起動・停止、デバイス値の読み書き、ログと稼働状況の確認を一元的に行えます。起動中のシミュレータの状態は自動的に更新され、操作した結果は画面下の通知とログに反映されます。',
          'This application brings simulator start and stop, device read and write, and log and status monitoring together in one place. The state of running simulators refreshes automatically, and every action you take is reported in the notifications at the bottom of the screen and in the log.',
        ),
      },
      {
        kind: 'table',
        head: [L('プロトコル', 'Protocol'), L('ベンダ', 'Vendor'), L('対象シリーズ', 'Series'), L('既定ポート', 'Default port'), L('状態', 'Status')],
        rows: [
          [L('MC プロトコル', 'MC protocol'), L('三菱電機', 'Mitsubishi Electric'), 'Q / iQ-R / iQ-F (FX5)', '5000', L('対応済み', 'Supported')],
          [L('FINS', 'FINS'), L('オムロン', 'OMRON'), 'CS / CJ / CP / NJ / NX', '9600', L('対応済み', 'Supported')],
          ['Host Link', L('キーエンス', 'KEYENCE'), 'KV / KV-Nano', '5100', L('対応済み', 'Supported')],
          ['Modbus TCP', 'Open', L('TCP Slave', 'TCP Slave'), '502', L('対応済み', 'Supported')],
        ],
      },
      {
        kind: 'note',
        text: L(
          'MC プロトコルは 3E / 4E フレームの binary・ASCII 両方に対応し、TCP と UDP の両方を使えます。',
          'The MC protocol supports both 3E and 4E frames in binary and ASCII, over TCP and UDP.',
        ),
      },
      {
        kind: 'note',
        text: L(
          'OPC UA はシミュレータではなく公開レイヤです。設定で有効にすると、起動中のシミュレータ全体が PLCopen が定める OPC 30000 のアドレス空間の形で公開され、グローバル変数に相当するデバイスは GlobalVars、実行構成は Tasks と Programs の下に参照できます。通信は opc.tcp のみ対応です。',
          'OPC UA is not a simulator but a publishing layer. When enabled in the settings, every running simulator is published in the shape defined by the PLCopen OPC 30000 specification. Devices that behave like global variables appear under GlobalVars, and the execution structure under Tasks and Programs. Only opc.tcp is supported.',
        ),
      },
    ],
  },

  {
    id: 'quickstart',
    icon: '▶',
    title: L('起動方法', 'Getting Started'),
    blocks: [
      {
        kind: 'h3',
        text: L('シミュレータを起動する', 'Start a simulator'),
      },
      {
        kind: 'p',
        text: L('シミュレータを起動する最も簡単な方法はコンソール版です。', 'The simplest way to start a simulator is the console app.'),
      },
      {
        kind: 'code',
        text: [
          '# 三菱 MC シミュレータ（既定ポート 5000）',
          'dotnet run --project src/UnifiedDeviceSimulator.Console -- mitsubishi',
          '',
          '# ポートとシリーズを指定',
          'dotnet run --project src/UnifiedDeviceSimulator.Console -- mitsubishi --series FX5U_CPU_Binary --port 5002',
          '',
          '# オムロン FINS シミュレータ（既定ポート 9600）',
          'dotnet run --project src/UnifiedDeviceSimulator.Console -- omron --port 9601',
        ].join('\n'),
      },
      {
        kind: 'p',
        text: L('起動を止めたいときは Ctrl+C を押します。終了時にデバイス値のスナップショットを出すこともできます。', 'Press Ctrl+C to stop. You can also dump a snapshot of all device values on shutdown.'),
      },
      {
        kind: 'code',
        text: 'dotnet run --project src/UnifiedDeviceSimulator.Console -- mitsubishi --snapshot-out out/snapshot-{timestamp}.json',
      },
      {
        kind: 'h3',
        text: L('このアプリ（画面）を起動する', 'Start this application (the screens)'),
      },
      {
        kind: 'p',
        text: L(
          'アプリを起動すると、コンソールに開くアドレスが表示されます。そのアドレスをブラウザで開くと、この画面が表示されます。',
          'When the application starts, it prints the address to open in the console. Open that address in a browser to see these screens.',
        ),
      },
      {
        kind: 'code',
        text: 'dotnet run --project src/UnifiedDeviceSimulator.Web',
      },
      {
        kind: 'note',
        text: L(
          'ブラウザだけで操作できるため、サーバーにインストールして別の端末から操作することもできます。',
          'Everything is operated from a browser, so the application can be installed on a server and used from another machine.',
        ),
      },
    ],
  },

  {
    id: 'dashboard',
    icon: '◧',
    title: L('ダッシュボード', 'Dashboard'),
    blocks: [
      {
        kind: 'p',
        text: L('ダッシュボードはシステム全体の状態を一度に把握するための画面です。', 'The dashboard gives you a single view of the whole system.'),
      },
      {
        kind: 'ul',
        items: [
          L('System Status — 起動中のシミュレータがあるか', 'System Status — whether any simulator is running'),
          L('Active Simulators — 起動中 / 設定済みの台数', 'Active Simulators — running / configured count'),
          L('Connections — クライアント接続数の合計', 'Connections — total client connections'),
          L('Comm Errors — 直近 1 時間の通信エラー数', 'Comm Errors — communication errors in the last hour'),
        ],
      },
      { kind: 'h3', text: L('シミュレータの起動と停止', 'Starting and stopping simulators') },
      {
        kind: 'p',
        text: L('Running Simulators テーブルでは、各行の「開始 / 停止」で個々のシミュレータを操作できます。「全開始」「全停止」はまとめて操作します。全停止は取り消しできないため確認ダイアログを表示します。', 'In the Running Simulators table, use Start / Stop on each row to control one simulator. Start All and Stop All act on every simulator at once. Because Stop All is disruptive, it asks for confirmation first.'),
      },
      {
        kind: 'p',
        text: L('「＋ 新規」を押すと新規シミュレータ作成ダイアログが開きます。プロトコルを選ぶと、そのプロトコルで利用可能なシリーズと既定ポートが自動的に反映されます。', 'Press ＋ New to open the new-simulator dialog. Choosing a protocol automatically fills in the available series and default port.'),
      },
      {
        kind: 'p',
        text: L(
          '各行には「設定を変更」（✎）と「削除」（✕）があります。✎ ではプロトコル・シリーズ・ポート・シナリオを後から変更できます。停止中の行は設定の保存だけを行い、起動中の行は新しい設定で自動的に起動し直します。✕ は行を一覧から取り除きます。起動中の行を削除した場合は、まず停止してから取り除きます。他のクライアントや CLI が起動した行（✎ の無い行）は設定を変更できませんが、削除はできます。',
          'Each row has Edit settings (✎) and Delete (✕). Use ✎ to change the protocol, series, port, or scenario afterwards. For a stopped row this only saves the settings; for a running row the simulator restarts with the new settings. Use ✕ to remove the row from the list; a running row is stopped first. Rows started by another client or the CLI (no ✎ button) cannot be edited, but can be deleted.',
        ),
      },
      {
        kind: 'p',
        text: L('Available Simulators は設定画面で有効化したプロトコルモジュールだけが表示されます。無効なモジュールはボタンがグレーアウトし「設定で有効化が必要」と表示されます。', 'Available Simulators lists only the protocol modules enabled in Settings. Disabled modules show a greyed-out button labelled "Enable in Settings".'),
      },
      {
        kind: 'p',
        text: L('Device Monitor ではアドレスでの絞り込みと、監視デバイス行の追加ができます。入力欄にアドレス（例: D200）を入れて Enter を押すか「追加」ボタンを押してください。既に監視中のアドレスは警告が出ます。', 'In Device Monitor you can filter by address and add monitored devices. Type an address (for example D200) and press Enter or Add. Adding an address that is already monitored shows a warning.'),
      },
      {
        kind: 'p',
        text: L('Scenario (JSON) はデバイス初期値やタイマ設定をまとめて定義する JSON です。「読み込み」で適用、「保存」で書き出します。スナップショット保存先はコンソールの --snapshot-out に対応します。', 'Scenario (JSON) defines device initial values and timers in one file. Load applies it, Save writes it out. The snapshot output path maps to the console --snapshot-out option.'),
      },
    ],
  },

  {
    id: 'logs',
    icon: '☰',
    title: L('ログ', 'Logs'),
    blocks: [
      {
        kind: 'p',
        text: L('ログ画面ではアプリ内部の出来事をレベル別に確認できます。レベルは ERROR / WARN / INFO / DEBUG の 4 種です。', 'The Logs screen shows internal events grouped by level: ERROR / WARN / INFO / DEBUG.'),
      },
      {
        kind: 'ul',
        items: [
          L('上部のレベルカードをクリックすると、そのレベルの表示・非表示を切り替えられます（複数選択可）。', 'Click a level card at the top to show or hide that level (multiple levels can be active).'),
          L('検索欄でキーワードまたはソース名による絞り込みができます。', 'Use the search box to filter by keyword or source name.'),
          L('「スクロール停止」を有効にすると、新しいログが溜まっても表示位置が動きません。', 'Turn on Freeze scroll to keep the view still while new entries keep arriving.'),
          L('CSV ボタンで現在の表示件数を CSV に書き出せます。', 'The CSV button exports the number of rows currently shown.'),
          L('クリアは保持中のログをすべて削除します。確認ダイアログで確定する必要があります。', 'Clear deletes every retained log entry and must be confirmed in a dialog.'),
        ],
      },
      {
        kind: 'p',
        text: L('行をクリックすると詳細パネルが展開され、ID・ソース・レベルと全文を確認できます。もう一度クリックすると閉じます。', 'Click a row to expand a detail panel with the ID, source, level and the full message. Click again to collapse it.'),
      },
    ],
  },

  {
    id: 'client',
    icon: '⇄',
    title: L('クライアント', 'Client'),
    blocks: [
      {
        kind: 'p',
        text: L('クライアント画面は、実 PLC や起動中のシミュレータへ TCP/UDP で接続してデバイスの読み書きをする画面です。', 'The Client screen connects over TCP/UDP to a real PLC or a running simulator and reads or writes devices.'),
      },
      {
        kind: 'p',
        text: L('接続ボタンを押すと接続試行が始まり、試行中はスピナーと「接続中…」が表示されます。未接続の間は読込・書込・監視ボタンは無効になり、「接続後に利用できます」と案内が出ます。', 'Pressing Connect starts a connection attempt; while it runs you see a spinner and "Connecting…". While disconnected, the Read, Write and monitor buttons are disabled and a hint says they become available after connecting.'),
      },
      {
        kind: 'table',
        head: [L('項目', 'Field'), L('説明', 'Description')],
        rows: [
          [L('種別 / 番号', 'Type / Number'), L('デバイス種別（D, M, W など）と番号を分けて入力します。', 'Enter the device type (D, M, W, ...) and its number separately.')],
          [L('語数', 'Word count'), L('連続して読み書きする語（ワード）数。', 'Number of consecutive words to read or write.')],
          [L('読込フォーマット', 'Read format'), L('short / ushort / int / float / bool / hex から選択します。', 'Choose from short / ushort / int / float / bool / hex.')],
          [L('書込値', 'Value to write'), L('10 進数、0x 付き 16 進数、true / false が使えます。', 'Accepts decimal, 0x-prefixed hex, or true / false.')],
        ],
      },
      {
        kind: 'p',
        text: L('Supported Devices は、選択中のシリーズが扱うデバイス種別とプロトコルコードの一覧です。コンソールの list-devices コマンドと同じ情報を見られます。', 'Supported Devices lists the device types handled by the selected series and their protocol codes — the same information as the console list-devices command.'),
      },
      {
        kind: 'p',
        text: L('Continuous Monitoring では、監視に追加したデバイスの値とトレンドを一定間隔で追跡します。間隔はミリ秒で指定します。', 'Continuous Monitoring tracks the values and trend of devices you added, at the interval you set in milliseconds.'),
      },
    ],
  },

  {
    id: 'cli',
    icon: '❯',
    title: L('CLI / コンソール', 'CLI & Console'),
    blocks: [
      {
        kind: 'p',
        text: L('CLI / 設定ファイル画面では、コンソール版のコマンドを GUI から組み立てて実行できます。生成されたコマンドラインはそのままスクリプトや CI で再利用できます。', 'The CLI / Config screen builds and runs console commands from the GUI. The generated command line can be reused as-is in scripts or CI.'),
      },
      {
        kind: 'table',
        head: [L('コマンド', 'Command'), L('種類', 'Kind'), L('説明', 'Description')],
        rows: [
          ['mitsubishi', L('シミュレータ', 'Simulator'), L('三菱 MC プロトコル シミュレータを起動', 'Start the Mitsubishi MC protocol simulator')],
          ['omron', L('シミュレータ', 'Simulator'), L('オムロン FINS プロトコル シミュレータを起動', 'Start the Omron FINS protocol simulator')],
          ['--config <path>', L('シミュレータ', 'Simulator'), L('JSON 設定から複数シミュレータと REST API をヘッドレス起動', 'Start multiple simulators and the REST API headlessly from a JSON config')],
          ['read', L('クライアント', 'Client'), L('デバイス値の読み取り', 'Read a device value')],
          ['write', L('クライアント', 'Client'), L('デバイス値の書き込み', 'Write a device value')],
          ['list-devices', L('クライアント', 'Client'), L('プロトコル / シリーズが扱うデバイスを一覧表示', 'List devices supported by a protocol / series')],
          ['status', L('クライアント', 'Client'), L('シミュレータが起動しているか確認', 'Check whether a simulator is listening')],
        ],
      },
      {
        kind: 'table',
        head: [L('オプション', 'Option'), L('説明', 'Description')],
        rows: [
          ['--protocol <p>', 'mitsubishi (default) | omron'],
          ['--series <s>', L('三菱シリーズ（既定: QJ71E71_Binary_Station1）', 'Mitsubishi series (default: QJ71E71_Binary_Station1)')],
          ['--address <a>', L('デバイスアドレス（例: D100, DM100, M100）', 'Device address, e.g. D100, DM100, M100')],
          ['--value <v>', L('書き込む値（10進 / 0x 16進 / true / false）', 'Value to write (decimal / 0x hex / true / false)')],
          ['--format <f>', L('読込形式: short (default) | ushort | int | float | bool | hex', 'Read format: short (default) | ushort | int | float | bool | hex')],
          ['--host <ip>', L('接続先ホスト（既定: 127.0.0.1）', 'Target host (default: 127.0.0.1)')],
          ['--port <port>', L('接続先ポート（既定: プロトコル既定値）', 'Target port (default: protocol default)')],
          ['--udp', L('UDP トランスポートを使用', 'Use UDP transport')],
          ['--json', L('機械可読な JSON 出力', 'Machine-readable JSON output')],
          ['--scenario <path>', L('JSON シナリオからデバイス初期値を読み込み', 'Load device initial values from a JSON scenario')],
          ['--snapshot-out <path>', L('終了時に全デバイス値のスナップショットを保存', 'Save a snapshot of all device values on shutdown')],
        ],
      },
      {
        kind: 'p',
        text: L('終了コードはスクリプトからの成否判定に使えます。', 'Exit codes let scripts decide success or failure.'),
      },
      {
        kind: 'table',
        head: [L('コード', 'Code'), L('意味', 'Meaning')],
        rows: [
          ['0', L('成功', 'Success')],
          ['1', L('失敗（到達不可 / デバイスエラー）', 'Failure (unreachable / device error)')],
          ['2', L('エラー（引数不正）', 'Error (invalid arguments)')],
        ],
      },
      {
        kind: 'code',
        text: [
          'UnifiedDeviceSimulator.Console mitsubishi --port 5001',
          'UnifiedDeviceSimulator.Console mitsubishi --series FX5U_CPU_Binary --port 5002',
          'UnifiedDeviceSimulator.Console omron --port 9601',
          'UnifiedDeviceSimulator.Console mitsubishi --scenario examples/scenario-timer.json',
          '',
          '# 起動中のシミュレータに対するクライアントコマンド',
          'UnifiedDeviceSimulator.Console write --protocol mitsubishi --address D100 --value 1234',
          'UnifiedDeviceSimulator.Console read  --protocol mitsubishi --address D100 --json',
          'UnifiedDeviceSimulator.Console list-devices --protocol mitsubishi --series QJ71E71_Binary_Station1',
          'UnifiedDeviceSimulator.Console status --protocol omron --port 9600',
        ].join('\n'),
      },
      {
        kind: 'p',
        text: L('REST API を有効にすると、外部ツールからシミュレータを制御できます。', 'Enabling the REST API lets external tools control the simulators.'),
      },
      {
        kind: 'table',
        head: [L('Method', 'Method'), L('Path', 'Path'), L('説明', 'Description')],
        rows: [
          ['GET', '/api/simulators', L('起動中のシミュレータ一覧', 'List running simulators')],
          ['POST', '/api/simulators', L('シミュレータ起動', 'Start a simulator')],
          ['DELETE', '/api/simulators/{id}', L('シミュレータ停止', 'Stop a simulator')],
          ['GET', '/api/devices/{id}/{type}/{address}', L('デバイス値読み取り', 'Read a device value')],
          ['PUT', '/api/devices/{id}/{type}/{address}', L('デバイス値設定', 'Set a device value')],
          ['GET', '/api/scenarios', L('適用中シナリオ一覧', 'List applied scenarios')],
          ['POST', '/api/scenarios', L('シナリオ読込・適用', 'Load and apply a scenario')],
        ],
      },
    ],
  },

  {
    id: 'settings',
    icon: '⚙',
    title: L('設定', 'Settings'),
    blocks: [
      {
        kind: 'p',
        text: L('設定画面では表示言語、プロトコルモジュールの有効 / 無効、OPC UA 公開、ランタイム動作、接続情報をまとめて管理します。', 'Settings holds the display language, protocol module switches, OPC UA publishing, runtime behaviour and connection info.'),
      },
      {
        kind: 'ul',
        items: [
          L('表示設定 — UI の表示言語を切り替えます。選択はブラウザに保存され、リロード後も維持されます。', 'Appearance — switch the UI language. The choice is stored in your browser and survives reloads.'),
          L('Protocol Modules — ON にしたモジュールだけがダッシュボードの「Available Simulators」に表示されます。', 'Protocol Modules — only modules switched ON appear under "Available Simulators" on the dashboard.'),
          L('OPC UA 公開 — 有効にすると、起動中のシミュレータ全体が OPC UA で公開されます。ポートと公開アドレス数を指定でき、現在の接続先エンドポイントと公開中のシミュレータを一覧で確認できます。', 'OPC UA publishing — when enabled, every running simulator is published over OPC UA. Set the port and the number of published addresses, and see the current endpoint and published simulators.'),
          L('Runtime — 自動更新の有無、更新間隔、ログのリングバッファ上限、起動時の状態復元を指定します。', 'Runtime — auto refresh on/off, refresh interval, log ring-buffer limit, and state restore on startup.'),
          L('接続情報 — このアプリが接続しているサーバーのアドレスを表示します。', 'Connection info — shows the address of the server this application is connected to.'),
        ],
      },
      {
        kind: 'note',
        text: L('「リセット」で初期値に戻し、「設定を保存」で確定します。', 'Use Reset to return to defaults and Save Settings to apply.'),
      },
    ],
  },

  {
    id: 'language',
    icon: '🌐',
    title: L('言語の切り替え', 'Switching Language'),
    blocks: [
      {
        kind: 'p',
        text: L('UI は日本語と英語に対応しています。切り替え方法は 2 つあります。', 'The UI supports Japanese and English. There are two ways to switch.'),
      },
      {
        kind: 'ol',
        items: [
          L('ヘッダー右側の言語ボタン（地球儀アイコン）をクリックし、一覧から言語を選びます。', 'Click the language button at the right of the header (globe icon) and pick a language from the menu.'),
          L('設定画面の「表示設定 / Appearance」から言語を選びます。', 'Or pick a language under "Appearance" on the Settings screen.'),
        ],
      },
      {
        kind: 'ul',
        items: [
          L('初回表示時はブラウザの言語設定を見て、日本語以外なら英語で開きます。', 'On first load the app follows your browser language and opens in English if it is not Japanese.'),
          L('選択した言語はブラウザに記憶され、次回起動時も同じ言語で開きます。', 'Your choice is remembered by the browser, so the app reopens in the same language next time.'),
          L('画面の言語設定も連動して変わるため、スクリーンリーダーや翻訳ツールが正しい言語を認識します。', 'The language of the page itself changes with it, so screen readers and translation tools detect the right language.'),
          L('言語を変えるとヘッダー、ナビゲーション、表の見出し、ボタン、ツールチップ、トースト通知、説明書がすべて切り替わります。機種名や D100 などのデバイスアドレスはそのままです。', 'Switching language changes the header, navigation, table headings, buttons, tooltips, toast notifications and this manual. Model names and device addresses such as D100 stay as they are.'),
        ],
      },
    ],
  },

  {
    id: 'shortcuts',
    icon: '⌨',
    title: L('キーボード操作', 'Keyboard Operation'),
    blocks: [
      {
        kind: 'table',
        head: [L('キー', 'Key'), L('動作', 'Action')],
        rows: [
          ['Tab / Shift+Tab', L('ボタン・入力欄・表の行を順に移動', 'Move through buttons, inputs and table rows')],
          ['Enter', L('ダイアログの確定、アドレス入力欄での「追加」実行', 'Confirm a dialog, or run "Add" in the address input')],
          ['Esc', L('モーダルダイアログや言語メニュー、確認ダイアログを閉じる', 'Close modal dialogs, the language menu and confirm dialogs')],
          ['Space', L('チェックボックスの切り替え、ボタン実行', 'Toggle checkboxes and activate buttons')],
        ],
      },
      {
        kind: 'p',
        text: L('ページ読み込み直後は「本体へスキップ」リンクが表示されます。Tab を 1 回押すと現れ、Enter でナビゲーションを飛ばして本文へ移動できます。', 'Right after the page loads, a "Skip to main content" link is available. Press Tab once to reveal it and Enter to jump past the navigation into the main content.'),
      },
      {
        kind: 'p',
        text: L('狭い画面ではナビゲーションがドロワーになります。ヘッダー左の ☰ ボタンで開き、項目を選ぶと自動的に閉じます。', 'On narrow screens the navigation becomes a drawer. Open it with the ☰ button at the left of the header; it closes automatically once you pick an item.'),
      },
    ],
  },

  {
    id: 'troubleshooting',
    icon: '⚠',
    title: L('トラブルシューティング', 'Troubleshooting'),
    blocks: [
      {
        kind: 'table',
        head: [L('症状', 'Symptom'), L('考えられる原因', 'Likely cause'), L('対処', 'What to do')],
        rows: [
          [
            L('シミュレータが起動しない', 'Simulator fails to start'),
            L('ポートが既に使用中', 'Port already in use'),
            L('別のポートに変える（例: --port 5001）。ログに「ポート 5000 が使用中のため起動できませんでした」と出ます。', 'Use a different port (e.g. --port 5001). The log shows "Failed to start, port 5000 is already in use".'),
          ],
          [
            L('クライアントが接続できない', 'Client cannot connect'),
            L('シミュレータが起動していない / ホスト・ポート違い', 'Simulator not running, or wrong host/port'),
            L('status コマンドで疎通確認し、ホストとポート、TCP/UDP の設定を見直す。', 'Check reachability with the status command, then re-check host, port and the TCP/UDP setting.'),
          ],
          [
            L('読んだ値が想定と違う', 'Read value looks wrong'),
            L('読込フォーマットの不一致', 'Read format mismatch'),
            L('float を short で読むと別値になります。--format をデータの型に合わせる。', 'Reading a float as short gives a different number. Match --format to the data type.'),
          ],
          [
            L('exit 2 が返る', 'Exit code 2 returned'),
            L('引数が不正', 'Invalid arguments'),
            L('--help でusage を確認し、シリーズ名とアドレス書式（D100 / DM100 / M100）を確かめる。', 'Run --help for usage, and verify the series name and address format (D100 / DM100 / M100).'),
          ],
          [
            L('ログが流れ続けて見られない', 'Logs keep scrolling'),
            L('自動スクロール', 'Auto scroll'),
            L('ログ画面で「スクロール停止」を有効にする。', 'Turn on Freeze scroll on the Logs screen.'),
          ],
          [
            L('UI の言語が切り替わらない', 'UI language does not change'),
            L('ブラウザのストレージ制限', 'Browser storage restrictions'),
            L('シークレットモード等では保存できない場合があります。表示自体はその場で切り替わります。', 'In private browsing the choice may not persist. The display itself still switches immediately.'),
          ],
        ],
      },
    ],
  },

  {
    id: 'glossary',
    icon: '📖',
    title: L('用語集', 'Glossary'),
    blocks: [
      {
        kind: 'table',
        head: [L('用語', 'Term'), L('意味', 'Meaning')],
        rows: [
          ['MC プロトコル / MC protocol', L('三菱電機の PLC と上位局が通信するためのプロトコル。3E / 4E フレームがある。', 'Mitsubishi Electric protocol for communication between a PLC and an upper station. Comes in 3E and 4E frames.')],
          ['FINS', L('オムロンの PLC 通信プロトコル。UDP と TCP がある。', 'OMRON PLC communication protocol, available over UDP and TCP.')],
          ['OPC UA', L('ベンダ中立の産業用通信規格。本アプリはサーバとして動作し、起動中のシミュレータ全体を公開する。シミュレータ自体ではない。', 'Vendor-neutral industrial communication standard. This app acts as a server that publishes every running simulator. It is not itself a simulator.')],
          ['公開レイヤ / Publishing layer', L('シミュレータの値を上位システムへ渡すための層。OPC UA が該当し、起動・停止に追従してアドレス空間を更新する。', 'A layer that hands simulator values up to higher-level systems. OPC UA plays this role, keeping its address space in sync as simulators start and stop.')],
          ['OPC 30000', L('PLCopen が定める OPC UA のアドレス空間の規約。グローバル変数に相当するデバイスを GlobalVars 配下に置くなどの形を参考にしている。', 'The PLCopen convention for an OPC UA address space. The simulator follows its shape, for example placing devices that behave like global variables under GlobalVars.')],
          ['アクセス局 / Access station', L('MC プロトコルで通信相手を識別する番号。シリーズ名に Station1 などで表れる。', 'In MC protocol, the number identifying a communication partner, shown in series names as Station1 and so on.')],
          ['デバイス / Device', L('PLC のメモリ領域。D はデータレジスタ、M は内部リレーなど。', 'A memory area of the PLC, such as D for data registers or M for internal relays.')],
          ['語 / Word', L('16 ビット単位。32 ビット値は 2 語で扱う。', 'A 16-bit unit. A 32-bit value occupies 2 words.')],
          ['シナリオ / Scenario', L('デバイス初期値やタイマ動作をまとめた JSON ファイル。', 'A JSON file grouping device initial values and timer behaviour.')],
          ['スナップショット / Snapshot', L('終了時に書き出す全デバイス値の記録。', 'A record of all device values written out on shutdown.')],
          ['ヘッドレス / Headless', L('GUI なしでコンソールや設定ファイルのみから起動すること。', 'Running without a GUI, started only from the console or a config file.')],
        ],
      },
    ],
  },
]

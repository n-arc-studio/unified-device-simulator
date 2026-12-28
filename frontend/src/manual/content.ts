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
export const manualUpdatedAt = '2026-12-28'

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
    id: 'login',
    icon: '🔒',
    title: L('ログインとユーザー', 'Sign In & Users'),
    blocks: [
      {
        kind: 'p',
        text: L(
          'このアプリはすべての操作を認証で保護しています。ブラウザで開くとログイン画面が表示されるので、ユーザー名とパスワードを入力して入室します。セッションは HttpOnly のクッキーで保持され、8 時間（操作すると延長）で切れます。',
          'Every action in this application is protected by authentication. Opening it in a browser shows a sign-in screen; enter your user name and password to continue. The session is kept in an HttpOnly cookie and expires after 8 hours of inactivity, extending each time you work.',
        ),
      },
      {
        kind: 'h3',
        text: L('最初の管理者', 'The first administrator'),
      },
      {
        kind: 'p',
        text: L(
          'ユーザーが 1 もいない状態で起動すると、管理者アカウントを作成します。コンソールで起動した場合はその場でユーザー名とパスワードを聞かれます。Docker など対話できない環境では環境変数で渡します。',
          'When the application starts with no users at all, it creates an administrator. A console start prompts you for the user name and password. Non-interactive environments such as Docker take them from environment variables instead.',
        ),
      },
      {
        kind: 'code',
        text: [
          '# Docker / docker compose（必須）',
          'cp .env.example .env      # UDS_ADMIN_PASSWORD をここで設定',
          'docker compose up -d --build',
          '',
          '# docker run の場合',
          'docker run -d -p 5080:5080 -e UDS_ADMIN_PASSWORD="Your-Password-1" unified-device-simulator/web:local',
        ].join('\n'),
      },
      {
        kind: 'note',
        text: L(
          'パスワードは 8 文字以上で、大文字・小文字・数字を含める必要があります。既定の共通パスワードは無く、設定せずにコンテナを起動すると起動を中止します。',
          'Passwords must be at least 8 characters and include an uppercase letter, a lowercase letter, and a digit. There is no shared default password, and a container started without one refuses to start.',
        ),
      },
      {
        kind: 'h3',
        text: L('ロール', 'Roles'),
      },
      {
        kind: 'p',
        text: L('ユーザーには 3 つのロールを割り当てます。できることが違うので、運用に合わせて割り当ててください。', 'Each user holds one of three roles. What a role may do differs, so assign them to match how the system is run.'),
      },
      {
        kind: 'table',
        head: [L('ロール', 'Role'), L('できること', 'Allowed'), L('できないこと', 'Denied')],
        rows: [
          [L('閲覧者 (viewer)', 'viewer'), L('一覧・状態・統計・ログ・監査を見る', 'View lists, status, statistics, logs and the audit trail'), L('起動・停止・書き込み・設定変更', 'Start, stop, write and change settings')],
          [L('操作者 (operator)', 'operator'), L('閲覧に加え、起動・停止・値の書き込み・シナリオ適用', 'Everything a viewer can do, plus start, stop, write values and apply scenarios'), L('設定変更・ユーザー管理・CLI・ログ全消去', 'Change settings, manage users, run the CLI, purge logs')],
          [L('管理者 (admin)', 'admin'), L('すべての操作、ユーザー管理、監査ログの消去', 'Every operation, user management, and purging the audit trail'), '—'],
        ],
      },
      {
        kind: 'h3',
        text: L('パスワードの変更とログアウト', 'Change your password and sign out'),
      },
      {
        kind: 'p',
        text: L(
          '画面上部のユーザー名横にある 🔑 からパスワードを変更できます。⎋ はログアウトです。セッションが切れると、作業中の画面は閉じられてログイン画面へ戻ります。',
          'Use the 🔑 button beside your user name in the header to change your password, and ⎋ to sign out. When a session expires the current screen closes and you are returned to the sign-in screen.',
        ),
      },
      {
        kind: 'h3',
        text: L('ユーザー管理', 'User management'),
      },
      {
        kind: 'p',
        text: L(
          '管理者は「ユーザー」タブから新規作成・ロールの変更・削除ができます。管理者が最後の 1 人になると、その削除や降格は拒否されます（誰も入れなくなるのを防ぐため）。',
          'Administrators can create users and change or remove them from the Users tab. The last remaining administrator cannot be deleted or demoted, so that the system can never lock everyone out.',
        ),
      },
      {
        kind: 'h3',
        text: L('監査ログ', 'Audit trail'),
      },
      {
        kind: 'p',
        text: L(
          '起動・停止・書き込み・設定変更・CLI・ログインなどの操作は「誰がいつ何をしたか」として記録され、「監査」タブから確認できます。閲覧はすべてのロールで可能ですが、消去は管理者だけです。',
          'Actions such as starting, stopping, writing, changing settings, running the CLI, and signing in are recorded as who did what and when, and can be reviewed in the Audit tab. Every role may read the trail, but only administrators may purge it.',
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
          '各行には「設定を変更」（✎）と「削除」（✕）があります。✎ ではプロトコル・シリーズ・ポートを後から変更できます。停止中の行は設定の保存だけを行い、起動中の行は新しい設定で自動的に起動し直します。✕ は行を一覧から取り除きます。起動中の行を削除した場合は、まず停止してから取り除きます。他のクライアントや CLI が起動した行（✎ の無い行）は設定を変更できませんが、削除はできます。',
          'Each row has Edit settings (✎) and Delete (✕). Use ✎ to change the protocol, series, or port afterwards. For a stopped row this only saves the settings; for a running row the simulator restarts with the new settings. Use ✕ to remove the row from the list; a running row is stopped first. Rows started by another client or the CLI (no ✎ button) cannot be edited, but can be deleted.',
        ),
      },
      {
        kind: 'p',
        text: L(
          '行一覧（シミュレータ構成）はブラウザではなくサーバー側のデータベースに保存されます。どの端末から開いても同じ並びが並び、追加・変更・削除は自動で保存されるため、キャッシュクリアや別マシンからのアクセスで構成を失うことはありません。他の端末や CLI が起動したシミュレータは、プロトコル・シリーズ・ポートが一致する行に「起動中」として付き、どの行にも一致しない物だけが「外部起動」行として並びます。行一覧を初期状態へ戻すには「既定値に戻す」を使います。構成は全端末で共有されているため、リセットも全端末へ反映されます。監視アドレス・更新間隔・フォーマット・表示言語は引き続きブラウザ側に保存されます。',
          'The row list (the simulator profiles) lives in the server database rather than your browser. Every machine you open the dashboard from sees the same layout, and adds, edits and deletes are saved for you, so clearing your cache or switching machines no longer loses the configuration. A simulator started by another machine or the CLI is attached to the row whose protocol, series and ports match; only the ones that match nothing are listed as "external" rows. "Reset profiles" restores the default list — the configuration is shared, so the reset applies to every client too. The monitor address list, refresh interval, format and UI language stay in your browser.',
        ),
      },
      {
        kind: 'p',
        text: L(
          'Device Monitor は継続監視を行う唯一の場所です。アドレスでの絞り込み、監視行の追加と削除、更新間隔、表示フォーマット（short / dec / hex / bin / float）をまとめて操作できます。入力欄にアドレス（例: D200）を入れて Enter を押すか「追加」を押してください。既に監視中のアドレスは警告が出ます。監視アドレス・更新間隔・フォーマットはブラウザに保存され、再起動後も引き継がれます。クライアント画面の「監視に追加」も同じ一覧を使います。',
          'Device Monitor is the only place where continuous monitoring happens. Filter by address, add and remove rows, and set the refresh interval and display format (short / dec / hex / bin / float). Type an address (for example D200) and press Enter or Add; adding an address that is already monitored shows a warning. The address list, interval and format are stored in your browser and survive a restart. The "Add to Monitor" button on the Client screen feeds the same list.',
        ),
      },
      {
        kind: 'p',
        text: L(
          'シナリオ（デバイス初期値や値の自動変化の定義）とスナップショット（全デバイス値の書き出し）はサーバー側のファイルを扱うため、Web GUI からは行いません。コンソールの --scenario / --snapshot-out、設定 JSON の scenario、または REST API（POST /api/scenarios、POST /api/simulators/{id}/snapshot）をご利用ください。値の自動変化は「値の自動変化」パネルから起動中のシミュレータへ即時反映できます。',
          'Scenarios (device initial values and value-dynamics definitions) and snapshots (a dump of every device value) work with files on the server, so the Web GUI does not offer them. Use the console --scenario / --snapshot-out options, the scenario key in the settings JSON, or the REST API (POST /api/scenarios, POST /api/simulators/{id}/snapshot). Value dynamics can still be applied to a running simulator from the "Value dynamics" panel.',
        ),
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
        text: L('Supported Devices は、選択中のシリーズが扱うデバイス種別とプロトコルコードの一覧です。コンソールの list-devices コマンドと同じ情報を見られます。一覧は画面の高さに応じて大きく表示され、種別・名称・コードでの検索と bit / word の絞り込みができます。コードは 0xA8 のような 16 進表記でも、A8 のように先頭の 0x を省いても一致します。絞り込むと件数が「一致 M / 全 N 件」に変わり、一覧の末尾に総件数が出ます。', 'Supported Devices lists the device types handled by the selected series and their protocol codes — the same information as the console list-devices command. The list grows with your window height and can be searched by type, name or code, and filtered by bit or word. A code matches whether you type it as 0xA8 or just A8. While filtering, the count switches to "M of N matched" and the list ends with the total.'),
      },
      {
        kind: 'p',
        text: L(
          'この画面では継続監視を行いません。「監視に追加」を押すと、そのアドレスがダッシュボードの Device Monitor に登録され、値と推移が一定間隔で追跡されます。監視の間隔やフォーマットを変えたいときはダッシュボードで操作してください。',
          'This screen does not run continuous monitoring. Pressing "Add to Monitor" registers the address with the Device Monitor on the dashboard, which then tracks its value and trend. Change the interval or format on the dashboard.',
        ),
      },
      {
        kind: 'p',
        text: L(
          '「CLI ランナー」カードは、同じ接続先をコンソールクライアントとして叩くためのパネルです。サーバーが許可しているコマンド（read / write / list-devices / status）を一覧から選び、そのコマンドが受け付けるオプションだけを表示します。接続中のシミュレータがあればホスト・ポート・プロトコルを自動入力し、実行結果は下の履歴として積み残します。',
          'The "CLI Runner" card drives the same endpoint as a console client. Pick from the commands the server allows (read / write / list-devices / status); only the options that command accepts are shown. When a simulator is connected, host, port and protocol are prefilled, and every run is appended to the history below instead of overwriting the last one.',
        ),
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
        text: L('このページはコンソール版そのものの使い方です。GUI からの実行はクライアントタブの「CLI ランナー」、設定ファイルの編集は設定ファイルタブで行います。生成されたコマンドラインはそのままスクリプトや CI で再利用できます。', 'This page documents the console program itself. From the GUI, run commands with the "CLI Runner" card on the Client tab, and edit simulator.json on the Config File tab. The generated command line can be reused as-is in scripts or CI.'),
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
      { kind: 'h3', text: L('REST API', 'REST API') },
      {
        kind: 'p',
        text: L(
          'REST API を有効にすると、外部ツールからシミュレータを制御できます。エンドポイントの一覧は Web ホスト自身が OpenAPI 文書として公開するため、このマニュアルには書き写しません（手書きの表は実装と乖離するため廃止しました）。',
          'Enabling the REST API lets external tools control the simulators. The Web host publishes the endpoint list itself as an OpenAPI document, so this manual no longer transcribes it (the hand-maintained table drifted from the implementation and was removed).',
        ),
      },
      {
        kind: 'code',
        text: [
          '# API 仕様（OpenAPI 3）を取得',
          'curl http://localhost:5080/openapi/v1.json',
          '',
          '# Postman / Insomnia / OpenAPI Generator に読み込ませる',
          'openapi-generator-cli generate -i http://localhost:5080/openapi/v1.json -g python -o ./uds-client',
        ].join('\n'),
      },
      {
        kind: 'p',
        text: L(
          '文書は Development 限定ではなく常に公開されます。公開したくない場合は Web ホストを --no-openapi で起動してください。',
          'The document is published in every environment, not only Development. Start the Web host with --no-openapi if you would rather not expose it.',
        ),
      },
      { kind: 'h3', text: L('ヘッドレス設定 simulator.json', 'Headless configuration: simulator.json') },
      {
        kind: 'p',
        text: L(
          'Web ホストまたはコンソールを --config <path> で起動すると、GUI を使わずに複数のシミュレータと REST API をまとめて起動できます。設定ファイルは次の形式です。',
          'Start the Web host or the console with --config <path> to bring up several simulators and the REST API without the GUI. The file looks like this.',
        ),
      },
      {
        kind: 'code',
        text: [
          '{',
          '  "simulators": [',
          '    { "protocol": "mitsubishi", "series": "QJ71E71_Binary_Station1", "tcp": 5000, "udp": 5000 },',
          '    { "protocol": "omron", "tcp": 9600, "udp": 9600 },',
          '    { "protocol": "modbus", "tcp": 502 },',
          '    { "protocol": "keyence", "tcp": 5001, "scenario": "examples/scenario-timer.json" }',
          '  ],',
          '  "scenario": "examples/scenario-timer.json",',
          '  "api": { "enabled": true, "port": 8080 },',
          '  "logging": { "level": "Information" },',
          '  "opcua": { "enabled": true, "port": 4840, "range": 100, "pkiRoot": "/app/pki" }',
          '}',
        ].join('\n'),
      },
      {
        kind: 'table',
        head: [
          L('フィールド', 'Field'),
          L('型', 'Type'),
          L('必須', 'Required'),
          L('既定値', 'Default'),
          L('説明', 'Description'),
        ],
        rows: [
          ['simulators', 'array', L('必須', 'Required'), '[]', L('起動するシミュレータの一覧', 'The simulators to start')],
          ['simulators[].protocol', 'string', L('省略可', 'Optional'), '"mitsubishi"', 'mitsubishi / omron / keyence / modbus'],
          ['simulators[].series', 'string', L('省略可', 'Optional'), 'null', L('シリーズ名。省略で既定シリーズ', 'Series name; omitted means the protocol default')],
          ['simulators[].tcp', 'number', L('省略可', 'Optional'), 'null', L('TCP ポート。省略で OS が空きポートを払い出し', 'TCP port; omitted means the OS assigns a free port')],
          ['simulators[].udp', 'number', L('省略可', 'Optional'), 'null', L('UDP ポート。指定すると TCP と同時に待ち受ける', 'UDP port; when set the simulator also listens over UDP')],
          ['simulators[].scenario', 'string', L('省略可', 'Optional'), 'null', L('そのシミュレータに適用するシナリオ', 'Scenario applied to this simulator')],
          ['simulators[].dynamics', 'array', L('省略可', 'Optional'), '[]', L('起動と同時に適用する値の自動変化ルール（シナリオの dynamics と同形式）', 'Value-dynamics rules applied at startup (same shape as scenario dynamics)')],
          ['scenario', 'string', L('省略可', 'Optional'), 'null', L('個別指定のないシミュレータに適用される共通シナリオ', 'Scenario applied to simulators without their own')],
          ['api.enabled', 'boolean', L('省略可', 'Optional'), 'true', L('REST API を起動するか', 'Whether to start the REST API')],
          ['api.port', 'number', L('省略可', 'Optional'), '8080', L('REST API のリッスンポート', 'REST API listen port')],
          ['logging.level', 'string', L('省略可', 'Optional'), '"Information"', 'Trace / Debug / Information / Warning / Error / Critical / None'],
          ['opcua.enabled', 'boolean', L('省略可', 'Optional'), 'true', L('起動中のシミュレータを OPC UA で公開するか', 'Whether to publish running simulators over OPC UA')],
          ['opcua.port', 'number', L('省略可', 'Optional'), '4840', L('OPC UA のリッスンポート。0 で自動選択', 'OPC UA listen port; 0 picks a free port')],
          ['opcua.range', 'number', L('省略可', 'Optional'), '100', L('デバイス種別ごとに公開するアドレス数（1 以上）', 'Published addresses per device type (at least 1)')],
          ['opcua.pkiRoot', 'string', L('省略可', 'Optional'), 'null', L('自己署名証明書の保存先', 'Where self-signed certificates are stored')],
        ],
      },
      {
        kind: 'note',
        text: L(
          'JSON はコメント（//）と末尾カンマを読み込み時に許容します。未知のフィールドはエラーにならず黙って無視されるため、キーのスペルミスは設定が反映されない原因になります。CLI / 設定ファイル画面のエディタを使うと、フォームと JSON を行き来しながら検証したうえでファイルとして保存できます。',
          'The loader accepts // comments and trailing commas. Unknown fields do not raise an error — they are silently ignored, so a misspelled key is a common reason for a setting to have no effect. The editor on the CLI / Config screen lets you switch between form and JSON, validates the result, and saves it as a file.',
        ),
      },
      { kind: 'h3', text: L('値の自動変化（dynamics）', 'Value dynamics') },
      {
        kind: 'p',
        text: L(
          'インクリメント・乱数・サイン波などをルールとして定義し、起動中のデバイス値を周期で変化させます。ルールはシナリオファイルの dynamics、simulator.json の simulators[].dynamics、REST API、そしてダッシュボードの「値の自動変化」パネルから指定できます。',
          'Define rules such as increment or random to drive live device values on a schedule. Rules can come from the dynamics array of a scenario file, simulators[].dynamics in simulator.json, the REST API, or the "Value dynamics" panel on the dashboard.',
        ),
      },
      {
        kind: 'table',
        head: [L('モード', 'Mode'), L('挙動', 'Behaviour'), L('主なパラメータ', 'Key parameters')],
        rows: [
          ['increment', L('step ずつ加算し、max を超えたら min へ折り返す', 'Adds step, wrapping from max back to min'), 'step'],
          ['decrement', L('step ずつ減算し、min を下回ったら max へ折り返す', 'Subtracts step, wrapping from min back to max'), 'step'],
          ['random', L('min〜max の乱数を毎回設定する', 'Picks a random value between min and max'), '—'],
          ['sine', L('min〜max を periodMs でサイン波描画する', 'Sweeps min..max as a sine wave over periodMs'), 'periodMs'],
          ['toggle', L('values を周期ごとに切替（省略時は min / max）', 'Toggles through values, or min / max when omitted'), 'values'],
          ['sequence', L('values を先頭から順に適用し、末尾から周回する', 'Steps through values and loops back to the start'), 'values'],
        ],
      },
      {
        kind: 'code',
        text: [
          '{',
          '  "devices": [',
          '    { "type": "D", "address": 200, "value": 250, "format": "short" }',
          '  ],',
          '  "dynamics": [',
          '    { "id": "temperature", "type": "D", "address": 200, "mode": "sine",',
          '      "intervalMs": 200, "min": 180, "max": 320, "periodMs": 12000, "format": "short" },',
          '    { "id": "counter", "type": "D", "address": 201, "mode": "increment",',
          '      "intervalMs": 500, "step": 1, "min": 0, "max": 9999 }',
          '  ]',
          '}',
        ].join('\n'),
      },
      {
        kind: 'note',
        text: L(
          'id を省略すると {TYPE}{ADDRESS} が ID になります。同じ ID のルールは置き換わり、シナリオの dynamics より後に simulator.json の dynamics が適用されるため、同一 ID では設定ファイル側が優先されます。実行は 25 ms 分解能のタイマーで、シミュレータの停止中は一時停止し、再起動で再開します。',
          'Omitting id gives the rule the ID {TYPE}{ADDRESS}. Rules with the same ID replace each other, and simulators[].dynamics is applied after the scenario dynamics, so the config file wins for a shared ID. Rules run on a 25 ms resolution timer; they pause while the simulator is stopped and resume when it starts again.',
        ),
      },
    ],
  },

  {
    id: 'http',
    icon: '⌁',
    title: L('HTTP ランナー', 'HTTP Runner'),
    blocks: [
      {
        kind: 'p',
        text: L(
          'HTTP タブは、起動中の Web ホスト自身の REST API をブラウザから叩くコンソールです。エンドポイントの一覧はサーバーが公開する OpenAPI 文書（GET /openapi/v1.json）から作られるため、API 側へエンドポイントを追加すればここにも自動で現れます。マニュアルや README に手書きの API 表を置かないのはこのためです。',
          'The HTTP tab is a console for calling the running Web host\u2019s own REST API from the browser. The endpoint list is built from the OpenAPI document the server publishes (GET /openapi/v1.json), so adding an endpoint to the API makes it appear here too. That is why neither this manual nor the README carries a hand-written API table.',
        ),
      },
      {
        kind: 'ol',
        items: [
          L('メソッドを選び、続けてエンドポイントを選びます。', 'Pick a method, then the endpoint.'),
          L('パス / クエリパラメータを入力します。必須パラメータが空の間は送信できません。', 'Fill in the path and query parameters. Sending is blocked while a required parameter is empty.'),
          L('ボディを取るエンドポイントでは、スキーマから生成した JSON テンプレートが表示されるので、それを編集して送信します。', 'For endpoints that take a body, a JSON template generated from the schema is shown — edit it and send.'),
          L('ステータスコード / 所要時間 / 応答サイズ / 応答本文が表示されます。2xx は緑、4xx は橙、5xx は赤です。', 'You get the status code, elapsed time, response size and body. 2xx is green, 4xx amber, 5xx red.'),
        ],
      },
      {
        kind: 'note',
        text: L(
          '実行は実行履歴にも積まれ、後からレスポンス本文を開けます。一覧が古い場合は「一覧を再読込」で OpenAPI 文書を取得し直します。Web ホストを --no-openapi で起動すると文書が公開されないため、このタブはエラー表示になります。',
          'Every run is also recorded in the execution history, where you can reopen the response body later. Use "Reload list" to re-fetch the OpenAPI document when the list looks stale. Start the Web host with --no-openapi and the document is not published, so this tab shows an error instead of an empty list.',
        ),
      },
    ],
  },

  {
    id: 'history',
    icon: '⧗',
    title: L('実行履歴', 'Execution History'),
    blocks: [
      {
        kind: 'p',
        text: L(
          'クライアントタブと HTTP タブの下にある「実行履歴」は、このブラウザで明示的に実行した読み取り・書き込み・CLI コマンド・HTTP リクエストを 1 本の表にまとめたものです。両タブの履歴は同一で、どちらから実行しても同じ一覧に積もります。',
          'The "Execution history" card under the Client and HTTP tabs is a single table of the reads, writes, CLI commands and HTTP requests you ran explicitly in this browser. Both tabs share one history: whatever you run shows up in the same list.',
        ),
      },
      {
        kind: 'table',
        head: [L('種別', 'Kind'), L('対象', 'Target'), L('結果', 'Result'), L('展開時', 'When expanded')],
        rows: [
          [L('Read', 'Read'), L('アドレス（D100 など）', 'The address (e.g. D100)'), L('フォーマット済みの値', 'The formatted value'), L('serverId・word 数・フォーマットと値', 'serverId, word count, format and value')],
          [L('Write', 'Write'), L('アドレス ← 書き込み値', 'Address ← written value'), L('OK / エラー', 'OK or the error'), L('serverId・word 数・送信ボディと書き戻し値', 'serverId, word count, request body and read-back')],
          ['CLI', L('生成されたコマンドライン', 'The generated command line'), L('exit N', 'exit N'), L('ホスト・ポート・プロトコルと stdout / stderr', 'Host, port, protocol and stdout / stderr')],
          ['HTTP', L('METHOD と URL', 'METHOD and URL'), L('ステータスコード', 'Status code'), L('サマリ・クエリ・リクエストボディと応答', 'Summary, query, request body and response')],
        ],
      },
      {
        kind: 'ul',
        items: [
          L('行をクリックすると詳細と出力が開きます。失敗した行は左ボーダーが赤になります。', 'Click a row to open its detail and output. Failed rows get a red left border.'),
          L('上部のボタンで種別を絞り込めます。HTTP タブでは HTTP、クライアントタブではすべてが初期値です。', 'The buttons above the table filter by kind. The HTTP tab defaults to HTTP, the Client tab to All.'),
          L('「CSV 出力」で現在の絞り込み結果を CSV で保存できます。BOM を付けるため Excel で日本語ヘッダが文字化けしません。', '"Export CSV" saves the rows currently visible. A BOM is written so Excel reads the Japanese headers without mojibake.'),
          L('保持は最大 200 件で、古いものから消えます。出力が長い場合は 10,000 字で切ります。', 'Up to 200 entries are kept, oldest first out. Long output is truncated at 10,000 characters.'),
        ],
      },
      {
        kind: 'note',
        text: L(
          'デバイスモニタの周期読み取りは履歴に記録しません。1 秒周期で複数アドレスを監視すると数分で上限に達し、明示的に実行した操作が見えなくなるためです。サーバー側が記録する動作ログを見たい場合はログタブを使ってください。リロードすると履歴は消えます。',
          'The device monitor\u2019s periodic reads are never recorded. Polling several addresses once a second would fill the cap within minutes and hide the operations you actually ran. For what the server recorded, use the Logs tab instead. Reloading the page clears the history.',
        ),
      },
    ],
  },

  {
    id: 'config',
    icon: '❯',
    title: L('設定ファイル', 'Config File'),
    blocks: [
      {
        kind: 'p',
        text: L(
          '設定ファイルタブは、ヘッドレス設定 simulator.json を書くためのページです。起動方法、フォームと JSON の両方向で編集できるエディタ、設定項目のリファレンス表だけを置き、実行系（CLI ランナーなど）はクライアントタブにまとめました。',
          'The Config File tab is where you write the headless simulator.json. It holds only the start-up command, an editor you can drive from either the form or the JSON, and the settings reference table. Everything that runs things (the CLI runner and so on) lives on the Client tab.',
        ),
      },
      {
        kind: 'ol',
        items: [
          L(
            '「＋ 追加」で起動したいシミュレータを 1 枚ずつカードとして登録します。カードのヘッダにプロトコル・シリーズ・ポートの要約が表示され、「複製」で既存の設定を引き継げます。',
            'Add one card per simulator with "+ Add". The card header summarises the protocol, series and ports, and "Duplicate" clones an existing entry.',
          ),
          L(
            'カード内の「値の自動変化」を開くと、そのシミュレータだけの動的ルールを編集できます。',
            'Open "Dynamic values" inside a card to edit the dynamic rules for that simulator only.',
          ),
          L('REST API・ログレベル・共通シナリオ・OPC UA 公開を設定します。', 'Set the REST API, log level, shared scenario and OPC UA publishing.'),
          L('「JSON をコピー」または「simulator.json を保存」でファイルとして書き出します。', 'Export it with "Copy JSON" or "Save simulator.json".'),
          L('UnifiedDeviceSimulator.Web --config simulator.json で起動します。', 'Start it with UnifiedDeviceSimulator.Web --config simulator.json.'),
        ],
      },
      {
        kind: 'p',
        text: L(
          '編集モードは「フォーム」「JSON」「フォーム + JSON」の 3 択で、「フォーム + JSON」では広い画面でフォームと JSON を並べて同時に見られます。フォームと JSON は双方向で、エラーはフィールドの直下に、下部の「エラー N 件」から該当項目へジャンプできます。TCP ポートを空欄にすると起動時に自動で払い出されます。UDP 非対応のプロトコルでは UDP フィールドは無効になります。設定項目の意味が分からないときは、下の「設定項目」表に JSON のプロパティと 1:1 で対応する説明があります。',
          'The editor has three modes — Form, JSON, and Form + JSON; the last shows both side by side on wide screens. They stay in sync, errors appear directly under the offending field, and the "N error(s)" line at the bottom jumps to each one. Leave the TCP port blank to have it auto-assigned at start-up. The UDP field is disabled for protocols that do not use UDP. The "Settings reference" table below maps 1:1 to the JSON properties.',
        ),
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
        text: L(
          '設定画面で編集できるのは表示言語と OPC UA 公開だけです。対応プロトコルやシリーズは設定項目ではないため、このマニュアルにまとめました。',
          'Only the display language and OPC UA publishing are editable in Settings. Supported protocols and series are not settings, so they are documented here instead.',
        ),
      },
      {
        kind: 'ul',
        items: [
          L('表示設定 — UI の表示言語を切り替えます。選択はブラウザに保存され、リロード後も維持されます。', 'Appearance — switch the UI language. The choice is stored in your browser and survives reloads.'),
          L('OPC UA 公開 — 有効にすると、起動中のシミュレータ全体が OPC UA で公開されます。ポートと公開アドレス数を指定でき、現在の接続先エンドポイントと公開中のシミュレータを一覧で確認できます。', 'OPC UA publishing — when enabled, every running simulator is published over OPC UA. Set the port and the number of published addresses, and see the current endpoint and published simulators.'),
        ],
      },
      {
        kind: 'h3',
        text: L('対応プロトコルとシリーズ', 'Supported Protocols and Series'),
      },
      {
        kind: 'p',
        text: L(
          'このサーバーが対応するプロトコルです。シミュレータの起動はダッシュボードの「＋ 新規」から、実機への読み書きはクライアントタブから行います。既定ポートは最初のシリーズの値で、シリーズごとにずれる場合は次の表に示します。',
          'The protocols this server supports. Start a simulator with "＋ New" on the dashboard, and read or write a real device from the Client tab. The default port below is the first series; where it shifts per series, the following table lists each one.',
        ),
      },
      {
        kind: 'table',
        head: [
          L('プロトコル', 'Protocol'),
          L('ベンダ', 'Vendor'),
          L('トランスポート', 'Transport'),
          L('既定ポート', 'Default port'),
          L('シミュレータ', 'Simulator'),
          L('クライアント', 'Client'),
        ],
        rows: [
          ['MC Protocol', L('三菱電機', 'Mitsubishi Electric'), 'TCP / UDP', '5000', L('対応', 'Yes'), L('対応', 'Yes')],
          ['FINS', L('オムロン', 'OMRON'), 'TCP / UDP', '9600', L('対応', 'Yes'), L('対応', 'Yes')],
          ['SLMP', L('キーエンス', 'KEYENCE'), 'TCP / Serial', '5100', L('対応', 'Yes'), L('対応', 'Yes')],
          ['Modbus TCP', L('共通', 'Open'), 'TCP', '502', L('対応', 'Yes'), L('対応', 'Yes')],
        ],
      },
      {
        kind: 'p',
        text: L(
          '選択できるシリーズは以下のとおりです。MC プロトコルはアクセス局と binary / ASCII の組み合わせでシリーズを分けており、既定ポートも連動して変わります。',
          'The selectable series are listed below. The MC protocol splits series by access station and binary / ASCII framing, and the default port moves with each one.',
        ),
      },
      {
        kind: 'table',
        head: [L('プロトコル', 'Protocol'), L('シリーズ', 'Series'), L('既定ポート', 'Default port')],
        rows: [
          [
            'MC Protocol',
            'QJ71E71_Binary_Station1 · QJ71E71_Binary_Station2 · QJ71E71_Binary_Station3',
            '5000 / 5001 / 5002',
          ],
          [
            'MC Protocol',
            'QJ71E71_ASCII_Station1 · QJ71E71_ASCII_Station2 · QJ71E71_ASCII_Station3',
            '5010 / 5011 / 5012',
          ],
          ['MC Protocol', 'FX5U_CPU_Binary · FX5U_CPU_ASCII', '5020 / 5021'],
          ['MC Protocol', 'AJ71QE71_Station1 · AJ71QE71_Station2', '5030 / 5031'],
          ['FINS', 'FINS', '9600'],
          ['SLMP', 'SLMP', '5100'],
          ['Modbus TCP', 'TCP-Slave', '502'],
        ],
      },
      {
        kind: 'note',
        text: L(
          'シリーズ一覧は `GET /api/catalog/protocols` と `GET /api/catalog/series?protocol=<id>` でも取得できます。クライアントタブの「対応デバイス種別」は、起動中のシミュレータのプロトコルに絞ったデバイス一覧です。',
          'The same list is available from `GET /api/catalog/protocols` and `GET /api/catalog/series?protocol=<id>`. The "Supported device types" panel on the Client tab narrows that to the protocol of a running simulator.',
        ),
      },
      {
        kind: 'h3',
        text: L('OPC UA の公開アドレス数（range）', 'The OPC UA Published Address Count (range)'),
      },
      {
        kind: 'p',
        text: L(
          'OPC UA 公開の設定にある「公開するアドレス数」は、各デバイス種別について 0 番地から何番地までアドレス空間に生成するかを決める値です（`opcua.range`）。全アドレスをそのまま公開すると、三菱 MC の `D` だけで 12,288 点あり、種別数が数十あるため 1 シミュレータあたり数十万ノードになり、アドレス空間の構築も OPC クライアントの閲覧も破綻します。',
          'The "published addresses" setting decides how many addresses of each device type, counting from 0, are generated into the address space (`opcua.range`). Publishing every address is not viable: Mitsubishi MC alone has 12,288 `D` devices, and with dozens of device types a single simulator would produce hundreds of thousands of nodes, breaking both address space construction and OPC client browsing.',
        ),
      },
      {
        kind: 'p',
        text: L(
          '公開されるノード数は概ね「起動中シミュレータ数 × デバイス種別数 × この値」です。設定画面ではこの概算を入力欄の下に表示します。',
          'The published node count is roughly "running simulators × device types × this value". The Settings screen shows this estimate under the input.',
        ),
      },
      {
        kind: 'table',
        head: [L('値', 'Value'), L('向いている用途', 'Suited for'), L('目安', 'Rough scale')],
        rows: [
          [
            '10',
            L('疎通確認や少数アドレスの参照。閲覧は軽い。', 'Connectivity checks and referencing a handful of addresses. Browsing stays light.'),
            L('1 シミュレータあたり数百〜数千ノード', 'Hundreds to a few thousand nodes per simulator'),
          ],
          [
            '100',
            L('既定値。通常の検証で必要な範囲をカバーする。', 'The default. Covers the range a normal validation session needs.'),
            L('1 シミュレータあたり数千〜数万ノード', 'Thousands to tens of thousands of nodes per simulator'),
          ],
          [
            '1000',
            L('長年の実測値をまとめて参照するなど、広い範囲が本当に必要な場合。構築と閲覧が遅くなる。', 'When you genuinely need a wide range, such as browsing years of recorded values. Building and browsing get slow.'),
            L('1 シミュレータあたり数万〜数十万ノード', 'Tens to hundreds of thousands of nodes per simulator'),
          ],
        ],
      },
      {
        kind: 'note',
        text: L(
          '値を大きくしても参照できる範囲が広がるだけで、精度は変わりません。「OPC クライアントの閲覧が遅い」と感じたときは、まずこの値を下げてください。実ノード数は `GET /api/opcua` の公開情報で確認できます。',
          'Raising the value only widens the range you can browse; it does not add precision. If browsing from an OPC client feels slow, lower this value first. The real node count is available from `GET /api/opcua`.',
        ),
      },
      {
        kind: 'note',
        text: L(
          '「リセット」で初期値に戻し、「設定を保存」で確定します。サーバー側で効かない項目（自動更新の間隔や接続 URL など）は、画面を混乱させないため設定画面から削除しました。自動更新の間隔はダッシュボードの Device Monitor で指定します。',
          'Use Reset to return to defaults and Save Settings to apply. Items the server ignores (refresh interval, connection URLs) were removed from this screen to avoid confusion; set the refresh interval in the Device Monitor on the dashboard.',
        ),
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
        text: L('UI は日本語と英語に対応しています。設定画面の「表示設定 / Appearance」から切り替えます。', 'The UI supports Japanese and English. Switch it under "Appearance" on the Settings screen.'),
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
          ['Esc', L('モーダルダイアログや確認ダイアログを閉じる', 'Close modal dialogs and confirm dialogs')],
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

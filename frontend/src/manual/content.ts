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
export const manualUpdatedAt = '2026-12-31'

/**
 * 取扱説明書。
 * 画面で「何を押すとどうなるか」だけを扱う。実装・設定スキーマ・API の詳細は書かない
 * （それらは各画面のヒントと「設定項目」表、およびサーバーが公開する API 仕様が正）。
 */
export const manualSections: ManualSection[] = [
  {
    id: 'overview',
    icon: '◈',
    title: L('はじめに', 'Overview'),
    blocks: [
      {
        kind: 'p',
        text: L(
          'Unified Device Simulator は、実機のない環境で PLC や Modbus 機器との通信を確かめるためのアプリです。ブラウザからシミュレータを起動し、デバイスの値を読み書きしたり、監視したりできます。',
          'Unified Device Simulator lets you check how a PLC or Modbus device behaves without any real hardware. You start simulators in the browser, then read, write and monitor device values.',
        ),
      },
      {
        kind: 'p',
        text: L(
          '操作はすべてブラウザで行います。サーバーにインストールすれば、別の端末から同じ画面を操作することもできます。',
          'Everything is done in the browser. Install the app on a server and the same screens can be used from any other machine.',
        ),
      },
      { kind: 'h3', text: L('画面の一覧', 'The screens') },
      {
        kind: 'p',
        text: L(
          'サイドバーは上から「運用」「ツール」「設定」「ヘルプ」の 4 つにまとまっています。下表も同じ順です。',
          'The sidebar is grouped into four sections from the top: Operations, Tools, Configuration and Help. The table below follows the same order.',
        ),
      },
      {
        kind: 'table',
        head: [L('タブ', 'Tab'), L('何をするところ', 'What it is for')],
        rows: [
          [
            L('ダッシュボード', 'Dashboard'),
            L('シミュレータの起動と停止、稼働状況の確認、デバイスモニタ、値の自動変化', 'Start and stop simulators, check their status, monitor devices, set value dynamics'),
          ],
          [
            L('ログ', 'Logs'),
            L('アプリ内部の出来事をレベル別に見る、CSV に書き出す', 'Browse internal events by level and export them to CSV'),
          ],
          [
            L('クライアント', 'Client'),
            L('起動中のシミュレータへ値を読み書きする、対応デバイス一覧、CLI ランナー', 'Read and write a running simulator, browse supported device types, run the CLI runner'),
          ],
          [
            L('メモリマップ', 'Memory Map'),
            L('アドレス空間をグリッドで俯瞰し、書込・ルール・変化の状態を色で見る', 'Survey the address space as a grid and see written, rule-driven and changing cells by colour'),
          ],
          [
            L('HTTP', 'HTTP'),
            L('このサーバーの API をブラウザから実行する', 'Call this server\u2019s API from the browser'),
          ],
          [
            L('設定ファイル', 'Config File'),
            L('GUI なしでまとめて起動するための設定ファイルを作る', 'Build the configuration file used to start everything without the GUI'),
          ],
          [L('設定', 'Settings'), L('表示言語と OPC UA 公開の設定', 'Display language and OPC UA publishing')],
          [
            L('ユーザー（管理者のみ）', 'Users (admin only)'),
            L('ユーザーの作成とロールの変更', 'Create users and change their roles'),
          ],
          [L('マニュアル', 'Manual'), L('この説明書。検索と印刷ができます', 'This manual. It can be searched and printed')],
        ],
      },
      { kind: 'h3', text: L('対応プロトコル', 'Supported protocols') },
      {
        kind: 'table',
        head: [L('プロトコル', 'Protocol'), L('ベンダ', 'Vendor'), L('既定ポート', 'Default port'), L('待ち受け', 'Transport')],
        rows: [
          ['Mitsubishi MC', L('三菱電機', 'Mitsubishi Electric'), '5000', 'TCP / UDP'],
          ['Omron FINS', 'OMRON', '9600', 'TCP / UDP'],
          ['Keyence Host Link (SLMP)', 'KEYENCE', '5100', 'TCP'],
          ['Modbus TCP', L('共通', 'Open'), '502', 'TCP'],
        ],
      },
      {
        kind: 'note',
        text: L(
          'シミュレータの作成でシリーズを選ぶと、ポートはそのシリーズの既定値に自動で変わります。ポートを空欄にすると、空きポートが自動で割り当てられます。',
          'When you pick a series while creating a simulator, the port switches to that series\u2019 default automatically. Leave the port blank and a free port is assigned for you.',
        ),
      },
      {
        kind: 'note',
        text: L(
          'OPC UA はシミュレータではなく公開レイヤです。設定画面で有効にすると、起動中のシミュレータが OPC UA クライアントから参照できるようになります。',
          'OPC UA is not a simulator but a publishing layer. Enable it on the Settings screen and every running simulator becomes visible to OPC UA clients.',
        ),
      },
    ],
  },

  {
    id: 'quickstart',
    icon: '▶',
    title: L('はじめる', 'Getting Started'),
    blocks: [
      {
        kind: 'p',
        text: L('最初にやることは 4 つだけです。', 'There are only four things to do the first time.'),
      },
      {
        kind: 'ol',
        items: [
          L('ブラウザでアプリを開き、ユーザー名とパスワードでログインします。', 'Open the app in a browser and sign in with your user name and password.'),
          L('ダッシュボードで「＋ 新規」を押します。', 'Press "+ New" on the dashboard.'),
          L('設備・プロトコル・フォーマットを選び、ポートが自動で入ったら「起動」を押します。', 'Pick the equipment, protocol and format; the port fills in automatically, so press "Launch".'),
          L('行に表示されたポートに対して、クライアント画面で読み書きするか、デバイスモニタで監視します。', 'Read and write that port from the Client screen, or watch it in the Device Monitor.'),
        ],
      },
      {
        kind: 'p',
        text: L(
          'アプリを開くアドレスはサーバーの起動時に表示されます。既定では次のアドレスです。',
          'The address to open is printed when the server starts. By default it is:',
        ),
      },
      { kind: 'code', text: 'http://localhost:5080' },
      {
        kind: 'note',
        text: L(
          'シミュレータの構成（行の一覧）はサーバーに保存されます。どの端末から開いても同じ構成が表示され、追加・変更・削除は自動で保存されます。',
          'The simulator list (the rows) is stored on the server. Every machine shows the same rows, and adds, edits and deletes are saved for you.',
        ),
      },
      {
        kind: 'note',
        text: L(
          '監視アドレス、更新間隔、表示言語だけはブラウザに保存されます。つまり端末ごとに別々の設定です。',
          'Only the monitored address list, the refresh interval and the UI language are stored in your browser, so those are per machine.',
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
          'アプリを開くとログイン画面が表示されます。ユーザー名とパスワードを入力して「ログイン」を押します。情報が違う場合は「ユーザー名またはパスワードが違います」と出ます。',
          'Opening the app shows a sign-in screen. Enter your user name and password, then press "Login". If the details are wrong you get "Invalid user name or password".',
        ),
      },
      { kind: 'h3', text: L('最初の管理者', 'The first administrator') },
      {
        kind: 'p',
        text: L(
          'ユーザーが 1 もいない状態でサーバーを起動すると、管理者アカウントが作られます。コンソールで起動した場合はその場でユーザー名とパスワードを聞かれます。Docker など対話できない環境では、環境変数 UDS_ADMIN_PASSWORD で渡します。',
          'Starting the server with no users at all creates an administrator. A console start prompts you for the user name and password. Where prompting is impossible, such as Docker, pass them in the UDS_ADMIN_PASSWORD environment variable instead.',
        ),
      },
      {
        kind: 'note',
        text: L(
          'パスワードは 8 文字以上で、大文字・小文字・数字を含めてください。既定の共通パスワードは用意されていません。',
          'Passwords must be at least 8 characters and include an uppercase letter, a lowercase letter and a digit. There is no shared default password.',
        ),
      },
      { kind: 'h3', text: L('ロール', 'Roles') },
      {
        kind: 'p',
        text: L(
          'ユーザーには 3 つのロールを割り当てます。できることが違うので、運用に合わせて割り当ててください。',
          'Each user holds one of three roles. What a role may do differs, so assign them to match how the system is run.',
        ),
      },
      {
        kind: 'table',
        head: [L('ロール', 'Role'), L('できること', 'Allowed'), L('できないこと', 'Denied')],
        rows: [
          [
            L('閲覧者 (viewer)', 'viewer'),
            L('一覧・状態・ログ・監査を見る', 'View lists, status, logs and the audit trail'),
            L('起動・停止・書き込み・設定変更', 'Start, stop, write and change settings'),
          ],
          [
            L('操作者 (operator)', 'operator'),
            L('閲覧に加え、起動・停止・値の書き込み', 'Everything a viewer can do, plus start, stop and write values'),
            L('設定の変更・ユーザー管理・CLI・ログの全消去', 'Change settings, manage users, run the CLI, purge logs'),
          ],
          [
            L('管理者 (admin)', 'admin'),
            L('すべての操作、ユーザー管理、設定の変更', 'Every operation, user management and settings'),
            '—',
          ],
        ],
      },
      {
        kind: 'note',
        text: L(
          'ロールによってボタンが隠れるわけではありません。権限のない操作を実行するとエラーになります。',
          'Buttons are not hidden based on your role. Running an operation you are not allowed to run reports an error instead.',
        ),
      },
      { kind: 'h3', text: L('パスワードの変更とログアウト', 'Change your password and sign out') },
      {
        kind: 'p',
        text: L(
          'ヘッダーのユーザー名横にある 🔑 でパスワードを変更できます。新しいパスワードは 8 文字以上にし、「新しいパスワード（確認）」と同じ値を入力してください。⎋ はログアウトです。',
          'Use the 🔑 button beside your user name in the header to change your password. The new password must be at least 8 characters and must match the confirmation field. ⎋ signs you out.',
        ),
      },
      {
        kind: 'p',
        text: L(
          'セッションは 8 時間（操作すると延長）で切れます。切れるとログイン画面に戻ります。',
          'A session expires after 8 hours and is extended each time you work. When it expires you are returned to the sign-in screen.',
        ),
      },
      { kind: 'h3', text: L('ユーザー管理（管理者のみ）', 'User management (admin only)') },
      {
        kind: 'ul',
        items: [
          L('「ユーザー」タブの「ユーザー作成」で新規登録します。新しいユーザーは既定で viewer です。', 'Create accounts with "Create user" on the Users tab. New accounts are viewers by default.'),
          L('ロールは行のチェックボックスで変えると、その場で保存されます。', 'Change a role with the checkboxes on the row; it is saved immediately.'),
          L('「パスワード再設定」で他のユーザーのパスワードを置き換えられます。新しいパスワードはそのユーザーへ別の経路で伝えてください。', '"Reset password" replaces another user\u2019s password. Pass the new one on by a separate route.'),
          L('自分自身の行は削除できません。管理者が最後の 1 人になると、その削除や降格は拒否されます。', 'You cannot delete your own row. The last remaining administrator cannot be deleted or demoted.'),
        ],
      },
      { kind: 'h3', text: L('監査', 'Audit trail') },
      {
        kind: 'p',
        text: L(
          '起動・停止・書き込み・設定変更・ログインなどの操作は、「誰が・いつ・どこから」サーバーに記録されます。実行履歴カードの「監査」タブで見られます。リロードしても消えませんが、消すこともできません。',
          'Starting, stopping, writing, changing settings and signing in are recorded on the server as who did what and when. Review them in the Audit tab of the execution history card. They survive a reload and cannot be purged.',
        ),
      },
    ],
  },

  {
    id: 'layout',
    icon: '▦',
    title: L('画面の見方', 'The Screen'),
    blocks: [
      {
        kind: 'p',
        text: L(
          '画面は左のナビゲーション、上のヘッダー、下のステータスバーで構成され、中央に選択中のタブが表示されます。',
          'The screen has the navigation on the left, the header on top and a status bar at the bottom, with the selected tab in the middle.',
        ),
      },
      {
        kind: 'table',
        head: [L('表示', 'Item'), L('意味・操作', 'Meaning / action')],
        rows: [
          [
            L('● システム稼働中 / ○ システム停止中', '● SYSTEM ONLINE / ○ SYSTEM IDLE'),
            L('起動中のシミュレータがあるか。マウスを乗せると台数が出ます', 'Whether any simulator is running. Hover to see how many'),
          ],
          [L('ユーザー名 + ロール', 'User name + role'), L('ログイン中のアカウントとロール', 'The account you are signed in as and its role')],
          [L('🔑', '🔑'), L('パスワードの変更', 'Change your password')],
          [L('⎋', '⎋'), L('ログアウト', 'Sign out')],
          [L('?', '?'), L('この説明書を開く', 'Open this manual')],
          [L('☰', '☰'), L('狭い画面でナビゲーションを開く', 'Open the navigation on narrow screens')],
        ],
      },
      {
        kind: 'p',
        text: L(
          'ナビゲーションの下にはサーバーとの接続状態が出ます。「リアルタイム更新: 接続中」が正常で、切れると「再接続中」に変わります。サーバーに到達できないときは赤いバナーと「再試行」ボタンが表示されます。',
          'Below the navigation you see the connection to the server. "Live updates: connected" is normal; it switches to "reconnecting" if the link drops. When the server cannot be reached, a red banner and a "Retry" button appear.',
        ),
      },
      {
        kind: 'p',
        text: L(
          '下のステータスバーには、シミュレータの稼働数とクライアント接続数が常にあります。',
          'The status bar at the bottom always shows the running simulator count and the client connection count.',
        ),
      },
      { kind: 'h3', text: L('この説明書の使い方', 'Using this manual') },
      {
        kind: 'ul',
        items: [
          L('検索欄は日本語と英語の両方の本文を横断して検索します。該当しない項目は目次に取り消し線で残ります。', 'The search box looks through both the Japanese and English text. Sections that do not match stay in the contents with a strikethrough.'),
          L('目次の項目を押すと、そのセクションへ移動します（広い画面で表示されます）。', 'Press a contents entry to jump to that section (shown on wide screens).'),
          L('「印刷」で印刷用レイアウトに出力します。ナビゲーションと目次は印刷されません。', '"Print" produces a print layout. The navigation and contents are left out.'),
        ],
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
        text: L('ダッシュボードは、シミュレータを起動・停止し、稼働状況を確認する画面です。', 'The dashboard is where you start and stop simulators and check how they are doing.'),
      },
      { kind: 'h3', text: L('上部のカード', 'The cards at the top') },
      {
        kind: 'table',
        head: [L('カード', 'Card'), L('意味', 'Meaning')],
        rows: [
          [L('システム状態', 'System Status'), L('ONLINE / IDLE。起動中のシミュレータがあるか', 'ONLINE / IDLE — whether any simulator is running')],
          [L('稼働中シミュレータ', 'Active Simulators'), L('起動中 / 設定済みの台数', 'Running / configured count')],
          [L('接続数', 'Connections'), L('クライアント接続数の合計', 'Total client connections')],
          [L('スループット', 'Throughput'), L('1 秒あたりの読み書き回数', 'Reads and writes per second')],
        ],
      },
      {
        kind: 'p',
        text: L(
          'OPC UA を有効にしている場合は、その下に OPC UA の状態・接続先・公開中の台数が表示されます。',
          'When OPC UA is enabled, a strip below the cards shows its status, endpoint and how many simulators are published.',
        ),
      },
      { kind: 'h3', text: L('シミュレータを起動する', 'Starting a simulator') },
      {
        kind: 'ol',
        items: [
          L('「＋ 新規」を押します。', 'Press "+ New".'),
          L('設備・プロトコル・フォーマットの組み合わせを選ぶと、その組み合わせの既定ポートが自動で入ります。フォーマットはその設備で使えるものだけが選べます（例: 三菱 QnA はバイナリのみ）。', 'Picking an equipment / protocol / format combination fills in that combination\u2019s default port. Only the formats the equipment actually supports can be chosen (for example, Mitsubishi QnA is binary only).'),
          L('必要ならポートを変えます。空欄にすると空きポートが自動で割り当てられます。', 'Change the port if you need to. Leave it blank to have a free port assigned.'),
          L('UDP も使う場合はチェックを入れます（UDP ポートは TCP ポート + 100）。UDP を使わないプロトコルでは項目自体が出ません。', 'Tick UDP if you need it (the UDP port is the TCP port + 100). Protocols that do not use UDP do not show the option.'),
          L('「起動」を押します。', 'Press "Launch".'),
        ],
      },
      {
        kind: 'p',
        text: L(
          '起動すると行が増え、「起動しました」という通知とポートが表示されます。',
          'A new row appears, along with a notification telling you the simulator started and on which port.',
        ),
      },
      { kind: 'h3', text: L('行の見方', 'Reading the rows') },
      {
        kind: 'table',
        head: [L('列', 'Column'), L('意味', 'Meaning')],
        rows: [
          [
            L('名前', 'Name'),
            L('シミュレータの ID。この構成にない物には「外部起動」のバッジが付きます', 'The simulator ID. Anything not in your configuration is badged "external"'),
          ],
          [L('プロトコル', 'Protocol'), L('通信プロトコル', 'The protocol it speaks')],
          [
            L('エンドポイント', 'Endpoint'),
            L('接続先のポート。UDP を併用している場合は UDP も並びます', 'The port to connect to, plus UDP when it is also listening'),
          ],
          [L('接続', 'Connections'), L('接続中のクライアント数', 'How many clients are connected')],
          [L('読/書', 'R/W'), L('そのシミュレータが処理した読み取り / 書き込み回数', 'Reads and writes that simulator has handled')],
          [L('稼働時間', 'Uptime'), L('起動してからの時間。停止中は -', 'Time since it started; - while stopped')],
          [L('状態', 'Status'), L('点灯が起動中、消灯が停止中', 'Lit means running, dark means stopped')],
        ],
      },
      { kind: 'h3', text: L('ボタン', 'Buttons') },
      {
        kind: 'table',
        head: [L('ボタン', 'Button'), L('動作', 'What it does')],
        rows: [
          [
            L('開始 / 停止（行）', 'Start / Stop (row)'),
            L('そのシミュレータだけを起動・停止します', 'Starts or stops that simulator only'),
          ],
          [
            L('✎（行）', '✎ (row)'),
            L('プロトコル・シリーズ・ポートを変更します。停止中なら保存だけ、起動中なら新しい設定で起動し直します。「外部起動」の行には出ません', 'Changes the protocol, series or port. A stopped row is only saved; a running row restarts with the new settings. Not shown on "external" rows'),
          ],
          [
            L('✕（行）', '✕ (row)'),
            L('行を一覧から削除します（確認ダイアログはありません）。起動中なら先に停止します', 'Removes the row from the list (there is no confirmation dialog). A running simulator is stopped first'),
          ],
          [L('全開始', 'Start All'), L('停止中の行をまとめて起動します', 'Starts every stopped row at once')],
          [
            L('全停止', 'Stop All'),
            L('起動中をまとめて停止します。確認ダイアログが出ます。起動中が 0 台のときは押せません', 'Stops everything after a confirmation dialog. Disabled when nothing is running'),
          ],
          [
            L('既定値に戻す', 'Reset profiles'),
            L('保存済みの構成を消して既定の構成に戻します。確認ダイアログが出ます', 'Clears the saved configuration and restores the default rows, after a confirmation dialog'),
          ],
        ],
      },
      {
        kind: 'note',
        text: L(
          '構成はサーバーに保存され、全端末で共有されています。他の端末やコンソールが起動したシミュレータは、プロトコル・シリーズ・ポートが一致する行に「起動中」として付き、一致しない物だけが「外部起動」の行として並びます。「既定値に戻す」も全端末に反映されます。',
          'The configuration is stored on the server and shared by every machine. Simulators started elsewhere are attached to the row whose protocol, series and ports match; only the ones that match nothing appear as "external" rows. "Reset profiles" affects every machine too.',
        ),
      },
      { kind: 'h3', text: L('スループット（直近 60 秒）', 'Throughput (last 60 seconds)') },
      {
        kind: 'p',
        text: L(
          '直近 1 分間の読み書き回数をグラフで示します。バーにマウスを乗せると、その時点の回数がわかります。',
          'A graph of the reads and writes over the last minute. Hover a bar to see the count for that moment.',
        ),
      },
    ],
  },

  {
    id: 'monitor',
    icon: '◉',
    title: L('デバイスモニタ', 'Device Monitor'),
    blocks: [
      {
        kind: 'p',
        text: L(
          'デバイスモニタは、値を継続して監視する唯一の場所です。ダッシュボードにあります。',
          'The Device Monitor is the only place that keeps watching values. It sits on the dashboard.',
        ),
      },
      { kind: 'h3', text: L('監視の始め方', 'Start monitoring') },
      {
        kind: 'ol',
        items: [
          L('「対象シミュレータ」で監視するシミュレータを選びます（起動中の物だけが出ます）。', 'Pick the simulator to watch under "Target simulator" (only running ones are listed).'),
          L('「監視アドレスを追加」にアドレスを入力し、Enter を押すか「追加」を押します（例: D200）。', 'Type an address in "Add monitored address" and press Enter or "Add" (for example D200).'),
          L('「自動更新」がオンの間、設定した間隔で値が更新され続けます。', 'While "Auto refresh" is on, values keep updating at the interval you set.'),
        ],
      },
      {
        kind: 'table',
        head: [L('項目', 'Item'), L('既定値・意味', 'Default / meaning')],
        rows: [
          [L('対象シミュレータ', 'Target simulator'), L('起動中のシミュレータ。監視する相手です', 'A running simulator — the one being watched')],
          [
            L('新規追加時の既定', 'Default for new rows'),
            L('次に追加するアドレスの書式（ushort / short / int / uint / float / hex / bin / bool）', 'The format used for the next address you add (ushort / short / int / uint / float / hex / bin / bool)'),
          ],
          [L('自動更新', 'Auto refresh'), L('既定はオン。オンになっている間だけ周期で読み取ります', 'On by default. Periodic reading only happens while it is on')],
          [L('更新間隔(ms)', 'Refresh interval (ms)'), L('既定 2000。250 未満にはできません', '2000 by default. It cannot go below 250')],
          [L('更新', 'Refresh'), L('そのとき 1 回だけまとめて読み取ります', 'Reads every address once, right now')],
        ],
      },
      { kind: 'h3', text: L('行で変えられること', 'What you can change per row') },
      {
        kind: 'table',
        head: [L('項目', 'Item'), L('意味', 'Meaning')],
        rows: [
          [L('書式', 'Format'), L('値の読み方。行ごとに変えられます', 'How the value is decoded. Set per row')],
          [L('ワード数', 'Word count'), L('1w / 2w / 4w。32 ビットの値は 2w です', '1w / 2w / 4w. A 32-bit value takes 2w')],
          [
            L('ワード順', 'Word order'),
            L(
              '複数のワードに展開する順序。リトルエンディアン / ビッグエンディアンと、それぞれワードを入れ替えた 2 通りから選びます',
              'The order words are assembled in. Pick little endian, big endian, or either with the words swapped',
            ),
          ],
          [L('推移', 'Trend'), L('直近 24 点のグラフ', 'A sparkline of the last 24 readings')],
          [L('✕', '✕'), L('監視をやめます（確認なし）', 'Stops monitoring that address (no confirmation)')],
        ],
      },
      {
        kind: 'p',
        text: L(
          '書式を変えると、ワード数はその書式に合った値へ自動で変わります。値が読めていない場合は — 、まだ設定されていない値なら （未設定） と表示されます。',
          'Changing the format also adjusts the word count to what that format needs. An unreadable value shows —, and a value that has never been set shows (unset).',
        ),
      },
      {
        kind: 'note',
        text: L(
          '監視アドレスと更新の設定はブラウザに保存され、再起動後も引き継がれます。他の端末には引き継がれません。',
          'The address list and refresh settings are stored in your browser and survive a restart. They are not shared with other machines.',
        ),
      },
      {
        kind: 'note',
        text: L(
          'クライアント画面の「監視に追加」も、同じ一覧に登録します。間隔や書式を変えたいときはダッシュボードで操作してください。',
          'The "Add to Monitor" button on the Client screen feeds this same list. Change the interval or format here on the dashboard.',
        ),
      },
    ],
  },

  {
    id: 'dynamics',
    icon: '∿',
    title: L('値の自動変化', 'Value Dynamics'),
    blocks: [
      {
        kind: 'p',
        text: L(
          '値の自動変化を使うと、デバイス値を周期で変化させられます。温度のゆれやカウンタの加算を再現できます。ルールはシミュレータ構成と一緒にサーバーへ保存されるので、停止中やサーバー再起動後も残ります。',
          'Value dynamics change device values on a schedule, so you can reproduce a drifting temperature or an incrementing counter. Rules are stored on the server with the simulator configuration, so they survive a stop or a server restart.',
        ),
      },
      { kind: 'h3', text: L('ルールを追加する', 'Add a rule') },
      {
        kind: 'ol',
        items: [
          L('ダッシュボードの「値の自動変化」で、対象のシミュレータを選びます（停止中の構成も選べます）。', 'In "Value dynamics" on the dashboard, pick the simulator (stopped configurations can be selected too).'),
          L('「ルールを追加」を押します。', 'Press "Add rule".'),
          L('デバイス種別、アドレス、変化モード、周期、最小値、最大値を設定します。', 'Set the device type, address, mode, interval, minimum and maximum.'),
          L('「適用」を押すと、そのシミュレータにルールが反映されます。', 'Press "Apply" to push the rules to that simulator.'),
        ],
      },
      {
        kind: 'table',
        head: [L('変化モード', 'Mode'), L('動き', 'Behaviour'), L('追加で入力する項目', 'Extra field')],
        rows: [
          [
            L('インクリメント', 'Increment'),
            L('ステップずつ加算し、最大値を超えたら最小値へ折り返します', 'Adds the step each time, wrapping from the maximum back to the minimum'),
            L('ステップ', 'Step'),
          ],
          [
            L('デクリメント', 'Decrement'),
            L('ステップずつ減算し、最小値を下回ったら最大値へ折り返します', 'Subtracts the step each time, wrapping from the minimum back to the maximum'),
            L('ステップ', 'Step'),
          ],
          [L('ランダム', 'Random'), L('最小値〜最大値の乱数を毎回設定します', 'Sets a random value between the minimum and maximum each time'), '—'],
          [
            L('サイン波', 'Sine'),
            L('最小値〜最大値をサイン波でゆっくり動かします', 'Sweeps between the minimum and maximum as a slow sine wave'),
            L('周期 (ms)', 'Period (ms)'),
          ],
          [
            L('トグル', 'Toggle'),
            L('指定した値を周期ごとに切り替えます', 'Switches between the values you listed, one period at a time'),
            L('値の列', 'Value list'),
          ],
          [
            L('シーケンス', 'Sequence'),
            L('指定した値を先頭から順に適用し、末尾から周回します', 'Steps through the values you listed and loops back to the start'),
            L('値の列', 'Value list'),
          ],
        ],
      },
      { kind: 'h3', text: L('反映のタイミング', 'When changes take effect') },
      {
        kind: 'ul',
        items: [
          L('「有効」のチェックは、押した瞬間に反映されます。', 'The "Enabled" checkbox takes effect the moment you click it.'),
          L('ルールの追加・変更・削除は「適用」を押すまでサーバーに反映されません。未反映のときは「未適用の変更があります」と出ます。', 'Adding, editing or removing a rule is not sent until you press "Apply". Until then the panel says "You have unapplied changes".'),
          L('「すべて解除」で全ルールを一度に止められます。「再読込」でサーバーの状態を取得し直します。', '"Clear all" stops every rule at once. "Reload" fetches the current server state.'),
          L('停止中の構成を編集すると「停止中の変更は保存され、次回起動時に適用されます」と表示されます。', 'Editing a stopped configuration shows a note that the changes are saved and applied the next time it starts.'),
        ],
      },
      {
        kind: 'p',
        text: L(
          '起動中の構成では、ルールカードの下に最新値と適用回数が表示されます。',
          'For a running configuration, each rule card also shows its latest value and how many times it has been applied.',
        ),
      },
      {
        kind: 'note',
        text: L(
          'データ型を「自動」にすると、入力した値から判断した型とワード数が表示されます。2 ワードを超える型を選ぶとワード順を指定できます（Modbus はビッグエンディアンが一般的です）。',
          'Leaving the data type on "Auto" shows the type and word count the app inferred from your values. For types wider than 2 words you can choose the word order (big is usual for Modbus).',
        ),
      },
      { kind: 'h3', text: L('シナリオとの使い分け', 'Scenario or value dynamics') },
      {
        kind: 'p',
        text: L(
          'デバイス値を起動時にこうしておきたい、という需要は 2 通りの表現があります。時間とともに動くなら「値の自動変化」、ある時点の値を固定したまま起動したいならシナリオです。',
          'There are two ways to express "I want the device values to look like this". If they move over time, use value dynamics. If you want a fixed state at start-up, use a scenario.',
        ),
      },
      {
        kind: 'table',
        head: [L('', ''), L('シナリオ', 'Scenario'), L('値の自動変化', 'Value dynamics')],
        rows: [
          [
            L('何をするか', 'What it is'),
            L('ある時点のデバイス値のスナップショット', 'A snapshot of device values at one moment'),
            L('時間とともに値が変わるルール', 'Rules that change values over time'),
          ],
          [
            L('適用されるタイミング', 'When it applies'),
            L('起動時または「シナリオ読込」の 1 回だけ。その後はクライアントの書き込みで変わる', 'Once, at start-up or on "Load scenario". After that, client writes change the values'),
            L('有効な限り周期ごとに適用され続けます', 'Applied on every interval while enabled'),
          ],
          [
            L('どこに保存されるか', 'Where it is stored'),
            L('JSON ファイル（サーバーの外）。GUI には保存されません', 'A JSON file outside the server. Not stored by the GUI'),
            L('サーバー（シミュレータ構成と一緒に保存、再起動後も残る）', 'On the server, alongside the simulator configuration, and survives a restart'),
          ],
          [
            L('GUI での編集', 'Editing in the GUI'),
            L('ファイルのパスを指定するだけ。値そのものは「ログ」画面やスナップショットで書き出します', 'You only point at a file. The values themselves come from snapshot files you write out'),
            L('フォームで完結します', 'Fully editable in a form'),
          ],
        ],
      },
      {
        kind: 'note',
        text: L(
          'シナリオには dynamics を含められますが、GUI の「値の自動変化」パネルで編集・保存される物が正です。起動後にルールを変えたいときは、パネルを使ってください。',
          'A scenario may carry dynamics, but the rules shown in the "Value dynamics" panel are the authoritative ones and are the ones the GUI saves. Change rules after start-up from that panel.',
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
        text: L(
          'ログ画面では、アプリ内部の出来事をレベル別に見られます。レベルは ERROR / WARN / INFO / DEBUG の 4 種です。',
          'The Logs screen shows internal events grouped by level: ERROR / WARN / INFO / DEBUG.',
        ),
      },
      {
        kind: 'ul',
        items: [
          L('レベルカードをクリックすると、そのレベルの表示・非表示を切り替えられます（複数選択できます）。カードの右が件数です。', 'Click a level card to show or hide that level (several can be active at once). The number on the right is its count.'),
          L('検索欄はメッセージとソースの部分一致です。大文字と小文字は区別されます。', 'The search box matches part of the message or the source name, and it is case sensitive.'),
          L('「スクロール停止」をオンにすると、新しいログが溜まっても表示位置が動きません。', 'Turn on "Freeze scroll" to keep the view still while new entries keep arriving.'),
          L('「更新」でログを取得し直します。', '"Refresh" fetches the log again.'),
          L('「CSV」で、絞り込み後の全件を CSV ファイルに保存します。', '"CSV" saves every row currently matching your filter to a CSV file.'),
          L('「クリア」は保持中のログをすべて削除します。確認ダイアログで確定する必要があります。', '"Clear" deletes every retained log entry and must be confirmed in a dialog.'),
        ],
      },
      {
        kind: 'p',
        text: L(
          '行をクリックすると詳細が展開され、ID・ソース・レベル・全文（例外があればその内容）を見られます。もう一度クリックすると閉じます。',
          'Click a row to expand its detail: ID, source, level and the full message, plus the exception when there is one. Click again to collapse it.',
        ),
      },
      {
        kind: 'note',
        text: L(
          '表示は新しい 500 件までです。それ以上が必要なときは「CSV」でダウンロードしてください。ログはサーバーを再起動すると消えます。',
          'Only the newest 500 entries are displayed; use "CSV" when you need more. Restarting the server clears the log.',
        ),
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
        text: L(
          'クライアント画面は、起動中のシミュレータに対してデバイス値を読み書きする画面です。',
          'The Client screen reads and writes device values on a simulator that is currently running.',
        ),
      },
      { kind: 'h3', text: L('接続する', 'Connecting') },
      {
        kind: 'ol',
        items: [
          L('「対象シミュレータ」から選びます。', 'Pick the simulator under "Target simulator".'),
          L('「接続」を押すと、状態が「● 接続中」に変わり、読込と書込が使えるようになります。', 'Press "Connect". The status becomes "● Connected" and Read and Write become available.'),
          L('やめるときは「切断」を押します。対象のシミュレータが止まると、自動的に未接続に戻ります。', 'Press "Disconnect" when you are done. If that simulator stops, you are disconnected automatically.'),
        ],
      },
      {
        kind: 'note',
        text: L(
          '接続先はこのサーバーで起動中のシミュレータです。ホストとポートは表示のみで、変更はできません。',
          'The target is a simulator running on this server. The host and port are shown for reference only and cannot be changed.',
        ),
      },
      { kind: 'h3', text: L('読み書き', 'Reading and writing') },
      {
        kind: 'table',
        head: [L('項目', 'Field'), L('意味', 'Meaning')],
        rows: [
          [
            L('種別 / 番号', 'Type / Number'),
            L('デバイス種別（D、M、W など）と番号を分けて入れます', 'Enter the device type (D, M, W, ...) and its number separately'),
          ],
          [L('ワード数', 'Word count'), L('続けて読み書きするワード数', 'How many consecutive words to read or write')],
          [
            L('読込フォーマット', 'Read format'),
            L('ushort / short / int / uint / float / hex / bin / bool から選びます', 'Choose from ushort / short / int / uint / float / hex / bin / bool'),
          ],
          [L('書込値', 'Value to write'), L('数値で入力します', 'Enter a number')],
        ],
      },
      {
        kind: 'p',
        text: L(
          '「読込」の結果は「読み取り結果」ボックスに、使った書式とアドレス付きで表示されます。「監視に追加」を押すと、そのアドレスがダッシュボードのデバイスモニタに登録されます（接続していなくても押せます）。',
          'A read result appears in the "Read result" box together with the format and address used. "Add to Monitor" registers the address with the Device Monitor on the dashboard, and works even when you are not connected.',
        ),
      },
      {
        kind: 'note',
        text: L(
          '書込値に数値以外を入力すると、エラーにはならず 0 として送られます。書き込み後は読み直して値を確認してください。',
          'A non-numeric write value is not rejected — it is sent as 0. Read the address back after writing to confirm the value.',
        ),
      },
      { kind: 'h3', text: L('対応デバイス', 'Supported devices') },
      {
        kind: 'p',
        text: L(
          '選んだプロトコルとシリーズが扱うデバイス種別とコードの一覧です。種別・名称・コードで検索でき、bit / word で絞り込めます。コードは 0xA8 のように 0x を付けても、A8 だけでも一致します。絞り込むと件数が「一致 M / 全 N 件」に変わります。',
          'This list shows the device types and codes handled by the selected protocol and series. Search by type, name or code, and filter by bit or word. A code matches whether you type 0xA8 or just A8. While filtering, the count switches to "M of N matched".',
        ),
      },
      { kind: 'h3', text: L('CLI ランナー', 'CLI Runner') },
      {
        kind: 'p',
        text: L(
          'コンソール版のクライアントコマンドを GUI から実行できるパネルです。実行できるコマンドは read / write / list-devices / status で、選んだコマンドに必要な項目だけが表示されます。下の「コマンド」には実際に実行されるコマンドラインが出るので、「コピー」でスクリプトにそのまま使えます。実行結果は終了コードとして表示され、実行履歴に積もります。',
          'This panel runs the console client commands from the GUI. The commands available are read / write / list-devices / status, and only the fields a command needs are shown. The "Command" line below shows the command line that would really run, so "Copy" takes it straight into a script. Each run reports its exit code and is appended to the execution history.',
        ),
      },
      {
        kind: 'note',
        text: L(
          'サーバーが CLI を無効にして起動されている場合は実行できません。その場合は管理者に確認してください。',
          'If the server was started with the CLI disabled, running from here is not possible. Ask your administrator.',
        ),
      },
    ],
  },

  {
    id: 'map',
    icon: '▦',
    title: L('メモリマップ', 'Memory Map'),
    blocks: [
      {
        kind: 'p',
        text: L(
          'メモリマップは、起動中のシミュレータのアドレス空間をグリッドで俯瞰する画面です。どのアドレスが書込まれているか、どこが値の自動変化で動いているかを、色と値を一括して見られます。',
          'The Memory Map surveys a running simulator\u2019s address space as a grid. It shows at a glance which addresses have been written and which are moving under value dynamics, by colour and value.',
        ),
      },
      { kind: 'h3', text: L('見方', 'Reading it') },
      {
        kind: 'ol',
        items: [
          L('「対象シミュレータ」で、見たいシミュレータを選びます（起動中の物だけが出ます）。', 'Pick the simulator under \"Target simulator\" (only running ones are listed).'),
          L('「ビュー」でワードかビットを選び、「種別」からデバイス種別（D、M など）を選びます。選んだビューに存在する種別だけが一覧に出ます。', 'Choose Word or Bit under \"View\", then pick a device type (D, M, ...) under \"Type\". Only types that exist for the chosen view are listed.'),
          L('「ページ」で表示するアドレス数（128〜4096）を決め、◀ ▶ でウィンドウを移動します。「ジャンプ」にアドレスを入れて Enter を押すと、そのアドレスを含むページへ飛びます。', '\"Page\" sets how many addresses are shown (128 to 4096); ◀ ▶ move the window. Type an address in \"Jump\" and press Enter to go to the page containing it.'),
          L('「表記」でセルの値を 16 進と 10 進に切り替えます。「密度」は 1 行あたりのセル数（8 / 16 / 32）で、32 でも値は表示され、はみ出たら横スクロールします。', '\"Notation\" switches cell values between hex and decimal. \"Density\" sets the cells per row (8 / 16 / 32); even at 32 every value is shown and the grid scrolls sideways if it does not fit.'),
        ],
      },
      {
        kind: 'table',
        head: [L('項目', 'Item'), L('意味・動作', 'Meaning / action')],
        rows: [
          [L('自動更新', 'Auto refresh'), L('既定はオン。ダッシュボードのデバイスモニタと同じ更新間隔で、表示中のウィンドウを読み直します', 'On by default. Re-reads the visible window at the same interval the Device Monitor on the dashboard uses')],
          [L('更新', 'Refresh'), L('そのとき 1 回だけ読み直します', 'Reads the window once, right now')],
          [L('CSV エクスポート', 'Export CSV'), L('表示中のウィンドウだけを CSV ファイルに保存します', 'Saves just the visible window to a CSV file')],
        ],
      },
      { kind: 'h3', text: L('色の状態', 'Cell colours') },
      {
        kind: 'table',
        head: [L('状態', 'State'), L('意味', 'Meaning')],
        rows: [
          [L('未書込', 'Unwritten'), L('一度も値が設定されていないアドレス。セルには — と出ます', 'An address that has never been set; the cell shows —')],
          [L('書込済（静的）', 'Written (static)'), L('値が入っていて、変化もしていないアドレス', 'A set value that is not currently moving')],
          [L('ルール有効', 'Rule active'), L('「値の自動変化」のルールがこのアドレスに適用されています。32 ビットのルールは、使う複数のセルが同じルールで塗られます', 'A \"Value dynamics\" rule applies to this address. A 32-bit rule tints every word it uses')],
          [L('直近 tick で変化', 'Changed last tick'), L('前の更新と比べて値が変わりました', 'The value differs from the previous update')],
        ],
      },
      {
        kind: 'p',
        text: L(
          'セルにマウスを乗せると、アドレス・現在の値・適用中のルールがツールチップに出ます。',
          'Hover a cell to see its address, current value and the rules applied to it.',
        ),
      },
      { kind: 'h3', text: L('セルから操作する', 'Acting from a cell') },
      {
        kind: 'p',
        text: L(
          'セルをクリックするとメニューが開き、そこから 1 操作で次のことができます。',
          'Click a cell to open a menu with these one-step actions.',
        ),
      },
      {
        kind: 'table',
        head: [L('メニュー', 'Menu item'), L('動作', 'Action')],
        rows: [
          [L('監視に追加', 'Add to watch'), L('そのアドレスをダッシュボードのデバイスモニタに登録します', 'Registers the address with the Device Monitor on the dashboard')],
          [
            L('ルールを追加', 'Add rule'),
            L(
              'そのアドレスに増分のルール（周期 2000ms・ステップ 1・最大で折り返し）を追加し、ただちにサーバーへ反映します',
              'Adds an increment rule (2000 ms interval, step 1, wrapping at the maximum) and applies it to the server immediately',
            ),
          ],
          [
            L('この値を書き込む', 'Write this value'),
            L(
              'ワードなら 10 進または 0x 付きの 16 進、ビットなら on / off を入力して書き込みます。Enter で実行、Esc で閉じます',
              'Type a decimal or 0x-prefixed hex value (on / off for bits) and write it. Enter runs it, Esc closes the dialog',
            ),
          ],
        ],
      },
      {
        kind: 'note',
        text: L(
          'セルの値はサーバーのメモリ上にあります。サーバーを再起動するとすべて未書込に戻ります（ルール自体は構成と一緒に保存されます）。',
          'Cell values live in the server\u2019s memory. Restarting the server resets every cell to unwritten (the rules themselves are stored with the configuration).',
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
          'HTTP タブは、このサーバー自身の API をブラウザから実行するコンソールです。エンドポイントの一覧はサーバーが公開している情報から作られるため、API が増えるとここにも自動で現れます。',
          'The HTTP tab is a console for calling this server\u2019s own API from the browser. The endpoint list is built from what the server publishes, so new endpoints show up here automatically.',
        ),
      },
      {
        kind: 'ol',
        items: [
          L('「メソッド」を選びます（GET / POST / PUT / PATCH / DELETE）。', 'Pick the "Method" (GET / POST / PUT / PATCH / DELETE).'),
          L('「エンドポイント」を選びます。メソッドごとに一覧が変わります。', 'Pick the "Endpoint". The list changes with the method.'),
          L('パラメータを入力します。必須の項目が空のうちは「送信」を押せません。', 'Fill in the parameters. "Send" stays disabled while a required parameter is empty.'),
          L('ボディを取るエンドポイントでは JSON の雛形が自動で入るので、それを編集して送信します。「テンプレートに戻す」で元に戻せます。', 'For endpoints with a body, a JSON template is filled in for you — edit it and send. "Reset to template" restores it.'),
          L('結果としてステータスコード・所要時間・サイズ・応答が表示されます。2xx は緑、4xx は橙、5xx は赤です。', 'You get the status code, elapsed time, size and response body. 2xx is green, 4xx amber, 5xx red.'),
        ],
      },
      {
        kind: 'ul',
        items: [
          L('「リクエスト」には、実際に送られる URL が表示されます。', 'The "Request" box shows the URL that is actually sent.'),
          L('応答は「コピー」でクリップボードにコピーできます。', 'Use "Copy" to take the response to the clipboard.'),
          L('一覧が古いと感じたら「一覧を再読込」を押します。', 'Press "Reload list" when the list looks out of date.'),
        ],
      },
      {
        kind: 'note',
        text: L(
          '実行は実行履歴にも積まれ、後から応答を開けます。一覧を取得できない場合は、サーバーの管理者に確認してください。',
          'Every run is also recorded in the execution history, where you can reopen the response later. If the list cannot be loaded, ask your administrator.',
        ),
      },
    ],
  },

  {
    id: 'history',
    icon: '⧗',
    title: L('実行履歴と監査', 'Execution History & Audit'),
    blocks: [
      {
        kind: 'p',
        text: L(
          '実行履歴は、このブラウザで明示的に実行した読み取り・書き込み・CLI・HTTP リクエストを 1 本の表にまとめたものです。クライアントタブと HTTP タブで同じ一覧を共有しています。',
          'The execution history is a single table of the reads, writes, CLI commands and HTTP requests you ran explicitly in this browser. The Client and HTTP tabs share the same list.',
        ),
      },
      {
        kind: 'table',
        head: [L('種別', 'Kind'), L('対象', 'Target'), L('結果', 'Result')],
        rows: [
          ['Read', L('アドレス（D100 など）', 'The address (e.g. D100)'), L('読み取った値', 'The value read')],
          ['Write', L('アドレス ← 書き込み値', 'Address ← written value'), L('OK / エラー', 'OK or the error')],
          ['CLI', L('実行したコマンドライン', 'The command line that ran'), L('終了コード', 'Exit code')],
          ['HTTP', L('メソッドと URL', 'Method and URL'), L('ステータスコード', 'Status code')],
        ],
      },
      {
        kind: 'ul',
        items: [
          L('行をクリックすると詳細と出力が開きます。失敗した行は左の線が赤になります。', 'Click a row to open its detail and output. Failed rows get a red left border.'),
          L('上部のタブで種別を絞り込めます。', 'The tabs above the table filter by kind.'),
          L('「CSV 出力」で、今表示されている行だけを CSV に保存します。', '"Export CSV" saves only the rows currently visible.'),
          L('「クリア」で履歴を消せます（確認ダイアログが出ます）。', '"Clear" empties the history after a confirmation.'),
        ],
      },
      {
        kind: 'note',
        text: L(
          '実行履歴はブラウザのメモリにしか残らず、最大 200 件で、リロードすると消えます。デバイスモニタの周期読み取りは記録されません。操作として残したいものは「監査」タブを見てください。',
          'The history lives only in this browser, holds at most 200 entries, and is lost on reload. The Device Monitor\u2019s periodic reads are never recorded. For operations that must be kept, use the Audit tab.',
        ),
      },
      { kind: 'h3', text: L('監査タブ', 'The Audit tab') },
      {
        kind: 'p',
        text: L(
          '「監査」タブは、サーバーが記録した変更操作の一覧です（誰が・いつ・どこから）。列は時刻・ユーザー・操作・対象・結果・接続元で、リロードしても消えません。',
          'The Audit tab lists the change operations the server recorded (who, when, from where). Its columns are time, user, action, target, result and source, and they survive a reload.',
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
          '設定ファイルタブは、GUI を使わずにまとめて起動するための設定ファイル（simulator.json）を作る画面です。',
          'The Config File tab is where you build the simulator.json used to start everything without the GUI.',
        ),
      },
      { kind: 'h3', text: L('作り方', 'How to build it') },
      {
        kind: 'ol',
        items: [
          L('「＋ 追加」で、起動したいシミュレータを 1 枚ずつカードとして登録します。カードのヘッダーにプロトコル・シリーズ・ポートの要約が出ます。「複製」で既存の設定を引き継げます。', 'Register one card per simulator with "+ Add". The card header summarises the protocol, series and ports, and "Duplicate" clones an existing entry.'),
          L('各カードでプロトコル・シリーズ・TCP / UDP ポート・シナリオを指定します。TCP ポートを空欄にすると起動時に自動で割り当てられます。UDP を使わないプロトコルでは UDP の欄は押せません。', 'In each card set the protocol, series, TCP / UDP ports and scenario. Leave the TCP port blank to have it assigned at start-up. The UDP field is disabled for protocols that do not use UDP.'),
          L('シナリオの欄は、サーバーが読み込めるファイル（既定では起動時のカレントディレクトリ配下の *.json）をドロップダウンで選べます。そこに無いパスも入力できますが、その場合は起動時に存在確認されて失敗します。', 'The scenario field offers every file the server can load (by default any *.json under the directory the server was started in) as a dropdown. You can still type a path that is not listed, but then the existence check fails at start-up.'),
          L('カード内の「値の自動変化」を開くと、そのシミュレータだけのルールを編集できます。', 'Open "Value dynamics" inside a card to edit the rules for that simulator only.'),
          L('「REST API」「ログ」「OPC UA 公開」で共通の設定をまとめます。', 'Group the shared settings under "REST API", "Logging" and "OPC UA publishing".'),
          L('「simulator.json を保存」でファイルとして書き出します。', 'Export it with "Save simulator.json".'),
        ],
      },
      {
        kind: 'p',
        text: L(
          '編集モードは「フォーム」「JSON」「フォーム + JSON」の 3 択です。フォームと JSON は双方向で、JSON を直接編集してフォームに反映できます。',
          'The editor has three modes — Form, JSON, and Form + JSON. The two stay in sync, so you can edit the JSON directly and see it land in the form.',
        ),
      },
      {
        kind: 'p',
        text: L(
          '問題があるときは下部に「エラー N 件（クリックで該当項目へ）」と出ます。クリックすると該当する入力欄へ飛び、入力欄の直下にも同じエラーが表示されます。警告（△）は起動を妨げません。',
          'When something is wrong, the bottom line reads "N error(s) (click to jump to the field)". Clicking jumps to that input, which also shows the same message directly beneath it. Warnings (△) never block a start.',
        ),
      },
      {
        kind: 'table',
        head: [L('ボタン', 'Button'), L('動作', 'What it does')],
        rows: [
          [L('JSON をコピー', 'Copy JSON'), L('現在の設定をクリップボードにコピーします', 'Copies the current settings to the clipboard')],
          [L('simulator.json を保存', 'Save simulator.json'), L('ファイルとしてダウンロードします', 'Downloads it as a file')],
          [
            L('起動中のシミュレータから生成', 'Generate from running'),
            L('起動中のシミュレータの内容で、シミュレータ一覧を置き換えます', 'Replaces the simulator list with what is running right now'),
          ],
          [
            L('この設定で起動', 'Launch with these settings'),
            L('シミュレータだけをその場で起動します。エラーが 1 件でもあると押せません', 'Starts just the simulators right now. Disabled while any error remains'),
          ],
        ],
      },
      {
        kind: 'note',
        text: L(
          'この画面で編集した内容は、自動では保存されません。ファイルとして残したいときは必ず「simulator.json を保存」を押してください。',
          'Nothing on this screen is saved automatically. If you want the file, press "Save simulator.json" before leaving.',
        ),
      },
      {
        kind: 'note',
        text: L(
          '「この設定で起動」で効くのはシミュレータの一覧だけです。REST API・ログレベル・OPC UA・共通シナリオは、ファイルを起動オプション (--config) で渡したときだけ反映されます。',
          '"Launch with these settings" only applies the simulator list. The REST API, log level, OPC UA and shared scenario take effect only when the file is passed to the server with --config.',
        ),
      },
      {
        kind: 'note',
        text: L(
          'ただし Web ホストでは、--config の api・logging・opcua ブロックは読みません（シミュレータの一覧と共通シナリオのみ有効）。Web で OPC UA を設定するのは「設定」画面、REST API のポートは --port、ログレベルは --log-level です。api・logging・opcua が効くのはヘッドレス (UnifiedDeviceSimulator.Hosting) 起動だけです。',
          'On the Web host, however, the api, logging and opcua blocks of --config are not read at all (only the simulator list and the shared scenario apply). On the Web host, configure OPC UA on the Settings page, the API port with --port and the log level with --log-level. The api, logging and opcua blocks only apply to headless startup (UnifiedDeviceSimulator.Hosting).',
        ),
      },
      {
        kind: 'note',
        text: L(
          '共通シナリオ（JSON の scenario 直下）はフォームに入力欄がありません。JSON モードでのみ編集でき、効くのも --config で起動した場合だけです。GUI でシナリオを適用したいときは、シミュレータごとのシナリオを使うか、起動後に「シナリオ読込」で適用してください。',
          'The shared scenario (the top-level "scenario" key in the JSON) has no field in the form. Edit it in JSON mode; it takes effect only when the server is started with --config. To apply a scenario from the GUI, use a per-simulator scenario or load one after start-up with "Load scenario".',
        ),
      },
      {
        kind: 'note',
        text: L(
          '各項目の意味と既定値は、画面下の「設定項目」表にまとめてあります。実装とズレないよう、この説明書には書き写しません。',
          'Every field and its default is listed in the "Settings reference" table at the bottom of the screen. This manual deliberately does not copy that table, so it cannot drift out of date.',
        ),
      },
    ],
  },

  {
    id: 'console',
    icon: '>_',
    title: L('コンソールから使う', 'Using the Console'),
    blocks: [
      {
        kind: 'p',
        text: L(
          'GUI の代わりに、コマンドラインからサーバーやシミュレータを起動し、値の読み書きができます。GUI の「CLI ランナー」で作られるコマンドと同じ物が、そのままスクリプトや CI で使えます。',
          'Instead of the GUI you can start the server and simulators, and read and write values, from the command line. The same commands the "CLI Runner" builds in the GUI can be reused as-is in scripts and CI.',
        ),
      },
      { kind: 'h3', text: L('サーバー（Web ホスト）を起動する', 'Start the server') },
      {
        kind: 'code',
        text: [
          '# 起動後にブラウザを自動的に開く',
          'dotnet run --project src/UnifiedDeviceSimulator.Web -- --open',
          '',
          '# ポートを変えて起動',
          'dotnet run --project src/UnifiedDeviceSimulator.Web -- --port 5081',
          '',
          '# 設定ファイルを読み込んで起動',
          'dotnet run --project src/UnifiedDeviceSimulator.Web -- --config simulator.json',
        ].join('\n'),
      },
      {
        kind: 'p',
        text: L(
          '起動すると、開くアドレスがコンソールに表示されます。使えるオプションの一覧は --help で見られます。',
          'When it starts, the console prints the address to open. Run --help to see every option.',
        ),
      },
      { kind: 'h3', text: L('シミュレータだけを起動する', 'Start a single simulator') },
      {
        kind: 'code',
        text: [
          '# 三菱 MC（既定ポート 5000）',
          'dotnet run --project src/UnifiedDeviceSimulator.Console -- mitsubishi',
          '',
          '# シリーズとポートを指定',
          'dotnet run --project src/UnifiedDeviceSimulator.Console -- mitsubishi --series FX5U_CPU_Binary --port 5002',
          '',
          '# オムロン FINS（既定ポート 9600）',
          'dotnet run --project src/UnifiedDeviceSimulator.Console -- omron --port 9601',
        ].join('\n'),
      },
      {
        kind: 'p',
        text: L(
          '停止するには Ctrl+C を押します。終了時に全デバイス値を書き出すこともできます（--snapshot-out）。',
          'Press Ctrl+C to stop. You can also write out every device value on shutdown (--snapshot-out).',
        ),
      },
      {
        kind: 'note',
        text: L(
          'コンソールで直接起動できるのは mitsubishi と omron です。Keyence と Modbus は設定ファイル経由で起動してください。',
          'The console starts mitsubishi and omron directly. Start Keyence and Modbus through a configuration file.',
        ),
      },
      { kind: 'h3', text: L('起動中のシミュレータを読み書きする', 'Read and write a running simulator') },
      {
        kind: 'code',
        text: [
          '# 書き込み',
          'dotnet run --project src/UnifiedDeviceSimulator.Console -- write --protocol mitsubishi --address D100 --value 1234',
          '',
          '# 読み取り（JSON で出力）',
          'dotnet run --project src/UnifiedDeviceSimulator.Console -- read --protocol mitsubishi --address D100 --json',
          '',
          '# そのシリーズが扱うデバイス一覧',
          'dotnet run --project src/UnifiedDeviceSimulator.Console -- list-devices --protocol mitsubishi',
          '',
          '# 起動しているかの確認',
          'dotnet run --project src/UnifiedDeviceSimulator.Console -- status --protocol omron --port 9600',
        ].join('\n'),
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
          '設定画面で編集できるのは、表示言語と OPC UA 公開だけです。他は各画面で変更します。',
          'Only the display language and OPC UA publishing are editable here. Everything else is changed on the screen it belongs to.',
        ),
      },
      { kind: 'h3', text: L('表示設定', 'Appearance') },
      {
        kind: 'p',
        text: L(
          'UI の表示言語を切り替えます。選択はブラウザに保存され、リロード後も維持されます。',
          'Switch the UI language here. The choice is stored in your browser and survives a reload.',
        ),
      },
      { kind: 'h3', text: L('OPC UA 公開', 'OPC UA Publishing') },
      {
        kind: 'p',
        text: L(
          'OPC UA はシミュレータではなく、起動中のシミュレータ全体を公開するレイヤです。有効にすると、起動しているデバイスがそのまま OPC UA クライアントから参照できます。',
          'OPC UA is not a simulator but the layer that publishes every running simulator. Enable it and the running devices become readable from OPC UA clients.',
        ),
      },
      {
        kind: 'table',
        head: [L('項目', 'Item'), L('意味', 'Meaning')],
        rows: [
          [
            L('OPC UA で公開する', 'Publish over OPC UA'),
            L('オンにすると、起動中のシミュレータが公開されます', 'When on, every running simulator is published'),
          ],
          [
            L('リッスンポート', 'Listen port'),
            L('OPC UA の接続ポート。0 にすると空きポートを自動で選びます', 'The port OPC UA clients connect to. 0 picks a free port'),
          ],
          [
            L('公開するアドレス数', 'Published addresses'),
            L('デバイス種別ごとに、0 番地から何番地まで公開するか。プリセット（10 / 100 / 1,000）から選べます', 'How many addresses of each device type, counting from 0, are published. Pick a preset (10 / 100 / 1,000) or type a value'),
          ],
          [
            L('証明書ストアの保存先', 'Certificate store location'),
            L('自己署名証明書と信頼リストを置くフォルダ。空欄なら ~/.unified-device-simulator/opcua-pki', 'Folder for the self-signed certificate and the trust lists. Empty means ~/.unified-device-simulator/opcua-pki'),
          ],
          [
            L('バインドアドレス', 'Bind address'),
            L('待ち受けるアドレス。既定は 127.0.0.1（この端末専用）。外部から接続される場合だけ 0.0.0.0 などに変えます', 'The address to listen on. The default 127.0.0.1 serves this machine only; change it to 0.0.0.0 and the like only when clients connect from elsewhere'),
          ],
          [
            L('書き込みを許可する', 'Allow writes'),
            L('オフにすると OPC UA クライアントからの書き込みは拒否されます（既定はオフ）', 'While off, writes from OPC UA clients are refused. This is the default'),
          ],
          [
            L('セキュリティポリシー None を許可', 'Allow the None security policy'),
            L('暗号化なしの接続を許します。既定はオフで、Basic256Sha256 のみが案内されます', 'Permits unencrypted connections. Off by default, so only Basic256Sha256 is advertised'),
          ],
        ],
      },
      {
        kind: 'p',
        text: L(
          '現在の状態、接続先エンドポイント、公開中のシミュレータはその下で確認できます（ここからは変更できません）。',
          'The current status, the endpoint to connect to and the published simulators are listed below (they are read-only here).',
        ),
      },
      {
        kind: 'note',
        text: L(
          'OPC UA サーバーは起動時に自己署名証明書を「証明書ストアの保存先」へ作ります。既定のパスは起動ごとに変わらないため、そのフォルダを削除しない限り同じ証明書が再利用され、クライアント側の信頼設定は再起動を跨いで有効です。証明書を作り直したいときは、サーバーを停止してからフォルダごと削除してください。コンテナ運用では、このパスをボリュームに写さないと再起動のたびに新しい証明書になります。',
          'The OPC UA server writes a self-signed certificate into the "Certificate store location" when it starts. That default path is stable across runs, so unless you delete the folder the same certificate is reused and client-side trust survives a restart. To force a new certificate, stop the server and delete the folder. In a container, map this path to a volume, otherwise every restart generates a fresh certificate.',
        ),
      },
      {
        kind: 'note',
        text: L(
          'バインドアドレスを 0.0.0.0 などの外部向けにすると、サーバーログに警告が出ます。書き込み許可やセキュリティポリシー None を有効にしている場合は、その内容もあわせて警告します。バインドアドレスを変えると OPC UA は自動的に再接続し、自己署名証明書は作り直されるので、OPC クライアント側は証明書の再信頼が必要です。',
          'A bind address such as 0.0.0.0 logs a warning on the server, with extra warnings when write access or the None security policy is also enabled. Changing the bind address reconnects OPC UA and reissues the self-signed certificate, so OPC clients must trust it again.',
        ),
      },
      {
        kind: 'note',
        text: L(
          '公開するアドレス数は必要最小限にしてください。大きくすると参照できる範囲は広がりますが、OPC クライアントでの閲覧が遅くなります。入力欄の下に公開ノード数の概算が出ます。1 未満にはできません。',
          'Keep the published address count as small as you can. Raising it widens what you can browse but makes browsing from an OPC client slow. An estimate of the published node count appears under the field, and the value cannot be below 1.',
        ),
      },
      {
        kind: 'p',
        text: L(
          '変更は「設定を保存」で反映し、「リセット」で初期値に戻します。他のブラウザが先に保存していた場合はエラーになるので、ページを開き直してから再度実行してください。',
          'Apply changes with "Save Settings" and return to the defaults with "Reset". If another browser saved first you get an error; reopen the page and try again.',
        ),
      },
    ],
  },

  {
    id: 'language',
    icon: '🌐',
    title: L('言語', 'Language'),
    blocks: [
      {
        kind: 'p',
        text: L(
          'UI は日本語と英語に対応しています。設定画面の「表示設定」から切り替えます。',
          'The UI supports Japanese and English. Switch it under "Appearance" on the Settings screen.',
        ),
      },
      {
        kind: 'ul',
        items: [
          L('初回はブラウザの言語を見て決まります（日本語以外なら英語で開きます）。', 'On first load the app follows your browser language and opens in English if that is not Japanese.'),
          L('選択はブラウザに保存され、次回も同じ言語で開きます。', 'Your choice is remembered by the browser, so the app reopens in the same language.'),
          L('切り替えると、ヘッダー、ナビゲーション、表の見出し、ボタン、ツールチップ、通知、この説明書がすべてその言語になります。機種名や D100 などのアドレスはそのままです。', 'Switching changes the header, navigation, table headings, buttons, tooltips, notifications and this manual. Model names and device addresses such as D100 stay as they are.'),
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
          ['Enter', L('ダイアログの確定、アドレス入力欄での「追加」', 'Confirm a dialog, or run "Add" in the address input')],
          ['Esc', L('ダイアログを閉じる', 'Close a dialog')],
          ['Space', L('チェックボックスの切り替え、ボタンの実行', 'Toggle checkboxes and activate buttons')],
        ],
      },
      {
        kind: 'p',
        text: L(
          'ページを開いた直後は Tab を 1 回押すと「本体へスキップ」リンクが出ます。Enter でナビゲーションを飛ばして本文へ移動できます。',
          'Right after the page loads, press Tab once to reveal the "Skip to main content" link, then Enter to jump past the navigation.',
        ),
      },
      {
        kind: 'p',
        text: L(
          '狭い画面ではナビゲーションがドロワーになります。ヘッダー左の ☰ で開き、項目を選ぶと自動的に閉じます。',
          'On narrow screens the navigation becomes a drawer. Open it with the ☰ button at the left of the header; it closes once you pick an item.',
        ),
      },
    ],
  },

  {
    id: 'troubleshooting',
    icon: '⚠',
    title: L('困ったときは', 'Troubleshooting'),
    blocks: [
      {
        kind: 'table',
        head: [L('症状', 'Symptom'), L('考えられる原因', 'Likely cause'), L('対処', 'What to do')],
        rows: [
          [
            L('ログインできない', 'Cannot sign in'),
            L('ユーザー名またはパスワードが違う', 'Wrong user name or password'),
            L('画面に「ユーザー名またはパスワードが違います」と出ます。管理者にアカウントの確認を依頼してください', 'The screen says "Invalid user name or password". Ask your administrator to confirm the account'),
          ],
          [
            L('シミュレータが起動しない', 'A simulator will not start'),
            L('ポートが他のアプリに使われている', 'The port is already in use'),
            L('行の ✎ でポートを変えます（例: 5000 → 5005）', 'Change the port with ✎ on the row (for example 5000 → 5005)'),
          ],
          [
            L('起動・停止・書き込みでエラーになる', 'Start, stop or write reports an error'),
            L('ロールに権限がない', 'Your role is not allowed to do it'),
            L('viewer であれば、operator または admin に変更してもらう', 'If you are a viewer, ask to be raised to operator or admin'),
          ],
          [
            L('読込・書込ボタンが押せない', 'Read and Write are disabled'),
            L('未接続', 'You are not connected'),
            L('クライアント画面で対象シミュレータを選び「接続」を押します', 'On the Client screen pick the simulator and press "Connect"'),
          ],
          [
            L('読んだ値が想定と違う', 'The value read looks wrong'),
            L('書式またはワード数がデータに合っていない', 'The format or word count does not match the data'),
            L('読込フォーマットとワード数を変えて読み直します。32 ビットの値は 2w です', 'Read it again with a different format and word count. A 32-bit value takes 2w'),
          ],
          [
            L('監視値が更新されない', 'Monitored values do not update'),
            L('自動更新がオフ、または対象シミュレータが止まっている', 'Auto refresh is off, or the target simulator has stopped'),
            L('「自動更新」をオンにし、対象シミュレータが起動中か確認します', 'Turn "Auto refresh" on and check that the target simulator is running'),
          ],
          [
            L('ログが流れ続けて読めない', 'The log keeps scrolling past'),
            L('自動スクロール', 'Auto scroll'),
            L('ログ画面で「スクロール停止」をオンにします', 'Turn on "Freeze scroll" on the Logs screen'),
          ],
          [
            L('HTTP タブが一覧を取得できない', 'The HTTP tab cannot load the list'),
            L('サーバーが API の仕様を公開していない', 'The server is not publishing its API description'),
            L('「一覧を再読込」を押します。だめならサーバーの起動設定を管理者に確認します', 'Press "Reload list". If it still fails, ask your administrator how the server was started'),
          ],
          [
            L('CLI ランナーが実行できない', 'The CLI runner cannot run'),
            L('サーバーが CLI を無効にして起動されている', 'The server was started with the CLI disabled'),
            L('管理者に確認します。コンソール版はそのまま使えます', 'Ask your administrator. The console program still works'),
          ],
          [
            L('設定を変えたのに反映されない', 'A settings change had no effect'),
            L('「設定を保存」を押していない、または他のブラウザが先に保存した', 'You did not press "Save Settings", or another browser saved first'),
            L('「設定を保存」を押し、競合した場合はページを開き直してから再度実行します', 'Press "Save Settings"; if it conflicted, reopen the page and try again'),
          ],
          [
            L('実行履歴が消えた', 'The execution history is gone'),
            L('実行履歴はブラウザのメモリにしかない', 'The history only lives in this browser'),
            L('残したい操作は「監査」タブで見ます', 'Look in the Audit tab for operations that need to be kept'),
          ],
          [
            L('言語設定が次回も残らない', 'The language does not persist'),
            L('シークレットモードなどでは保存できない', 'Private browsing cannot store the choice'),
            L('表示自体はその場で切り替わります。通常モードで使ってください', 'The display still switches immediately. Use a normal browser window'),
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
          [L('デバイス', 'Device'), L('PLC のメモリ領域。D はデータレジスタ、M は内部リレーなど', 'A memory area of the PLC, such as D for data registers or M for internal relays')],
          [L('アドレス', 'Address'), L('デバイスと番号を合わせた表記（D100、DM100、M100 など）', 'The device and number written together, such as D100, DM100 or M100')],
          [L('ワード / word', 'Word'), L('16 ビットの単位。32 ビットの値は 2 ワード使います', 'A 16-bit unit. A 32-bit value takes 2 words')],
          [
            L('ワード順 / エンディアン', 'Word order / endianness'),
            L(
              '32 ビット以上の値を複数のワードへ展開する順序。画面ではリトルエンディアン / ビッグエンディアンと表示しますが、保存される値は little / big / littleWordSwap / bigWordSwap です',
              'The order in which wide values are spread across words. The UI shows little endian / big endian, while the stored values stay little / big / littleWordSwap / bigWordSwap',
            ),
          ],
          [L('bit / word', 'bit / word'), L('1 ビットで扱うデバイスと、16 ビットで扱うデバイス', 'Devices handled as one bit, and devices handled as 16 bits')],
          [
            L('シリーズ', 'Series'),
            L('機種ごとの通信設定のまとまり。選ぶとポートとデバイス一覧が変わります', 'A set of communication settings for a model range. Picking one changes the port and the device list'),
          ],
          [
            L('アクセス局', 'Access station'),
            L('MC プロトコルで通信相手を区別する番号。シリーズ名に Station1 のように現れます', 'In MC protocol, the number identifying a communication partner, shown in series names as Station1'),
          ],
          [L('MC プロトコル', 'MC protocol'), L('三菱電機の PLC との通信手順', 'The protocol used to communicate with Mitsubishi Electric PLCs')],
          [L('FINS', 'FINS'), L('OMRON の PLC との通信手順', 'The OMRON PLC communication protocol')],
          [L('SLMP / Host Link', 'SLMP / Host Link'), L('KEYENCE の KV シリーズとの通信手順', 'The protocol used with KEYENCE KV series controllers')],
          [L('Modbus TCP', 'Modbus TCP'), L('機器と Ethernet でやり取りする汎用的な通信手順', 'A general-purpose protocol for talking to devices over Ethernet')],
          [
            L('OPC UA', 'OPC UA'),
            L('上位システムと工場のデータをやり取りする共通規格。このアプリでは公開する側です', 'A common standard for passing plant data to higher-level systems. This app is the publishing side'),
          ],
          [
            L('シミュレータ構成', 'Simulator configuration'),
            L('ダッシュボードの行の一覧。サーバーに保存され、全端末で共有されます', 'The rows on the dashboard. Stored on the server and shared by every machine'),
          ],
          [
            L('外部起動', 'External'),
            L('この構成にないシミュレータが起動していること', 'A simulator that is running but is not part of your configuration'),
          ],
          [L('値の自動変化', 'Value dynamics'), L('デバイス値を周期で変化させるルール', 'Rules that change device values on a schedule')],
          [L('ヘッドレス', 'Headless'), L('GUI を使わず、設定ファイルだけで起動すること', 'Starting everything from a configuration file, without the GUI')],
          [L('実行履歴', 'Execution history'), L('このブラウザで実行した操作の一覧。リロードで消えます', 'The operations you ran in this browser; lost on reload')],
          [L('監査ログ', 'Audit trail'), L('サーバーが記録した変更操作の一覧。残ります', 'The change operations recorded by the server; kept permanently')],
        ],
      },
    ],
  },
]

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace UnifiedDeviceSimulator.OpcUa;

/// <summary>
/// 起動中のシミュレータを OPC UA アドレス空間へ公開し続けるゲートウェイ (#47)。
/// <see cref="OpcUaServerHost"/> がサーバそのもののライフサイクルを担うのに対し、
/// 本クラスは「いま公開しているシミュレータ集合」を保持し、増減を
/// <see cref="DeviceNodeManager.SyncSources"/> でライブ反映する。
/// 公開対象は <see cref="Publish"/> / <see cref="Unpublish"/> で起動前後どちらからでも変更でき、
/// 起動時に未反映だった分はアドレス空間構築時にまとめて取り込まれる。
/// </summary>
/// <remarks>
/// OPC UA はデバイスを模擬するのではなく、起動中のシミュレータ全体への標準化された
/// ノースバウンドのビューである。そのため <c>IDeviceSimulator</c> の実装としては置かず、
/// ここと別に公開レイヤとして扱っている。
/// </remarks>
public sealed class OpcUaGateway : IAsyncDisposable
{
    /// <summary>OPC UA の標準ポート。</summary>
    public const int DefaultPort = 4840;

    private readonly ILogger _logger;
    private readonly Dictionary<string, SimulatorDeviceSource> _sources = new(StringComparer.Ordinal);
    private readonly object _sync = new();
    private OpcUaServerHost? _host;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="logger">ロガー（省略可）</param>
    public OpcUaGateway(ILogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>サーバが起動しているか。</summary>
    public bool IsRunning
    {
        get
        {
            lock (_sync)
            {
                return _host is not null;
            }
        }
    }

    /// <summary>起動中のエンドポイント URL。未起動時は空文字。</summary>
    public string EndpointUrl
    {
        get
        {
            lock (_sync)
            {
                return _host?.EndpointUrl ?? string.Empty;
            }
        }
    }

    /// <summary>起動中の実ポート。未起動時は 0。</summary>
    public int Port
    {
        get
        {
            lock (_sync)
            {
                var url = _host?.EndpointUrl;
                if (string.IsNullOrEmpty(url))
                {
                    return 0;
                }

                return Uri.TryCreate(url, UriKind.Absolute, out var parsed) ? parsed.Port : 0;
            }
        }
    }

    /// <summary>起動中のバインドアドレス。未起動時は空文字 (#86)。</summary>
    public string BindAddress
    {
        get
        {
            lock (_sync)
            {
                return _host?.BindAddress ?? string.Empty;
            }
        }
    }

    /// <summary>
    /// 起動設定が抱えるセキュリティ上の注意 (#86)。未起動時は空。
    /// </summary>
    public IReadOnlyList<string> SecurityWarnings
    {
        get
        {
            lock (_sync)
            {
                return _host?.SecurityWarnings ?? Array.Empty<string>();
            }
        }
    }

    /// <summary>公開中のシミュレータ名（識別子）の一覧。</summary>
    public IReadOnlyList<string> PublishedNames
    {
        get
        {
            lock (_sync)
            {
                return _host?.DeviceNodes?.PublishedNames
                    ?? _sources.Keys.OrderBy(static k => k, StringComparer.Ordinal).ToList();
            }
        }
    }

    /// <summary>
    /// OPC UA サーバを起動する。既に公開しているシミュレータはそのままアドレス空間に載る。
    /// </summary>
    /// <param name="options">起動オプション。未指定時はループバック限定・読み取り専用・安全ポリシーのみ (#86)。</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    /// <exception cref="InvalidOperationException">既に起動している場合</exception>
    public async Task StartAsync(OpcUaHostOptions? options = null, CancellationToken cancellationToken = default)
    {
        var requested = options ?? new OpcUaHostOptions();
        OpcUaServerHost host;
        int published;

        lock (_sync)
        {
            if (_host is not null)
            {
                throw new InvalidOperationException("OPC UA ゲートウェイは既に起動しています");
            }

            host = new OpcUaServerHost(_sources.Values.ToList(), requested);
            _host = host;
            published = _sources.Count;
        }

        try
        {
            EnsurePortAvailable(host.BindAddress, requested.Port);
            await host.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            try
            {
                await host.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // 後始末の失敗で起動失敗の理由を隠さない。
            }

            lock (_sync)
            {
                if (ReferenceEquals(_host, host))
                {
                    _host = null;
                }
            }

            throw;
        }

        _logger.LogInformation(
            "OPC UA ゲートウェイを開始しました: {Endpoint}（公開 {Count} 台・書き込み {Write}）",
            host.EndpointUrl,
            published,
            host.WriteAccess ? "可" : "不可");

        foreach (var warning in host.SecurityWarnings)
        {
            _logger.LogWarning("OPC UA セキュリティ: {Warning}", warning);
        }
    }

    /// <summary>OPC UA サーバを停止する。公開対象の登録は保持される（再起動で復元）。</summary>
    public async Task StopAsync()
    {
        OpcUaServerHost? host;
        lock (_sync)
        {
            host = _host;
            _host = null;
        }

        if (host is null)
        {
            return;
        }

        await host.DisposeAsync().ConfigureAwait(false);
        _logger.LogInformation("OPC UA ゲートウェイを停止しました");
    }

    /// <summary>
    /// シミュレータを公開する。同名が既にあれば差し替える。
    /// サーバ起動中なら即座にアドレス空間へ追加される。
    /// </summary>
    /// <param name="source">公開対象</param>
    public void Publish(SimulatorDeviceSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        lock (_sync)
        {
            _sources[source.Name] = source;
            _host?.DeviceNodes?.SyncSources(_sources.Values.ToList());
        }
    }

    /// <summary>
    /// シミュレータの公開をやめ、アドレス空間からサブツリーを除去する。
    /// </summary>
    /// <param name="name">公開名（<see cref="SimulatorDeviceSource.Name"/>）</param>
    /// <returns>公開中だった場合 true</returns>
    public bool Unpublish(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        lock (_sync)
        {
            if (!_sources.Remove(name))
            {
                return false;
            }

            _host?.DeviceNodes?.SyncSources(_sources.Values.ToList());
            return true;
        }
    }

    /// <summary>
    /// 公開対象を丸ごと置き換える。既存の同名以外をすべて除去する。
    /// </summary>
    /// <param name="sources">置き換え後の公開対象</param>
    public void ReplaceAll(IEnumerable<SimulatorDeviceSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        lock (_sync)
        {
            _sources.Clear();
            foreach (var source in sources)
            {
                _sources[source.Name] = source;
            }

            _host?.DeviceNodes?.SyncSources(_sources.Values.ToList());
        }
    }

    /// <summary>
    /// リッスンポートが既に他プロセスへ使われていないか事前確認する (#47)。
    /// OPC UA スタックはバインドに失敗しても例外を投げずに「繋がらないサーバ」として
    /// 起動を完了することがあるため、失敗理由を明確な例外にして呼び出し側へ伝える。
    /// </summary>
    /// <param name="bindAddress">バインドするアドレス（<see cref="OpcUaServerHost.BindAddress"/> の正規化済み値）。</param>
    /// <param name="port">確認するポート。0 以下（自動払い出し）は何もしない。</param>
    /// <exception cref="InvalidOperationException">ポートが使用中の場合</exception>
    private static void EnsurePortAvailable(string bindAddress, int port)
    {
        if (port <= 0)
        {
            return;
        }

        // 実際にバインドするアドレスと同じ場所で確認しないと、
        // ループバック限定の公開なのに全アドレス用のポートが空いているかだけを見て誤判定する。
        var address = System.Net.IPAddress.TryParse(bindAddress.Trim('[', ']'), out var parsed)
            ? parsed
            : System.Net.IPAddress.Any;

        try
        {
            var probe = new System.Net.Sockets.TcpListener(address, port);
            probe.Start();
            probe.Stop();
        }
        catch (System.Net.Sockets.SocketException ex)
        {
            throw new InvalidOperationException(
                $"OPC UA ポート {port}（{bindAddress}）は既に使用中です。他のプロセスが待機しているか、設定で別ポートを指定してください。",
                ex);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }
}

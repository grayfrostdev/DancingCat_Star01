using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DancingCat
{
    // OBS 브라우저 소스용 초경량 로컬 HTTP + SSE 서버
    public class ObsOverlayServer : IDisposable
    {
        private const int DefaultPort = 18282;
        private const int MaxPortAttempts = 10;

        private TcpListener? listener;
        private CancellationTokenSource? cts;
        private readonly ConcurrentDictionary<int, Stream> sseClients = new();
        private int nextClientId = 0;

        // 최신 고양이 상태 (신규 접속 클라이언트 초기 전송용)
        private volatile int currentCatType = 1;
        private volatile int currentFrame = 0;
        private double currentAngle = 0;
        private readonly object stateLock = new();

        public int Port { get; private set; } = DefaultPort;
        public bool IsRunning => listener != null;
        public string OverlayUrl => $"http://localhost:{Port}/";

        // 서버 시작 (기본 포트 충돌 시 순차적으로 빈 포트 탐색)
        public bool start()
        {
            if (IsRunning) return true;

            for (int offset = 0; offset < MaxPortAttempts; offset++)
            {
                int candidatePort = DefaultPort + offset;
                try
                {
                    var tcpListener = new TcpListener(IPAddress.Loopback, candidatePort);
                    tcpListener.Start();

                    listener = tcpListener;
                    Port = candidatePort;
                    cts = new CancellationTokenSource();
                    _ = Task.Run(() => acceptLoopAsync(cts.Token));
                    return true;
                }
                catch (SocketException)
                {
                    // 포트가 사용 중이면 다음 포트 시도
                }
            }

            return false;
        }

        // 서버 중지 및 연결된 SSE 클라이언트 정리
        public void stop()
        {
            if (!IsRunning) return;

            try { cts?.Cancel(); } catch { }
            try { listener?.Stop(); } catch { }

            listener = null;
            cts?.Dispose();
            cts = null;

            foreach (var pair in sseClients)
            {
                if (sseClients.TryRemove(pair.Key, out var stream))
                {
                    try { stream.Dispose(); } catch { }
                }
            }
        }

        // 현재 고양이 상태를 갱신하고 연결된 모든 OBS 클라이언트에 즉시 전송
        public void broadcastState(int catType, int frame, double angle)
        {
            lock (stateLock)
            {
                currentCatType = catType;
                currentFrame = frame;
                currentAngle = angle;
            }

            if (sseClients.IsEmpty) return;

            byte[] payload = buildSsePayload(catType, frame, angle);
            foreach (var pair in sseClients)
            {
                try
                {
                    pair.Value.Write(payload, 0, payload.Length);
                    pair.Value.Flush();
                }
                catch
                {
                    // 끊어진 클라이언트 제거
                    if (sseClients.TryRemove(pair.Key, out var broken))
                    {
                        try { broken.Dispose(); } catch { }
                    }
                }
            }
        }

        // 클라이언트 연결 수락 루프
        private async Task acceptLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested && listener != null)
            {
                try
                {
                    TcpClient client = await listener.AcceptTcpClientAsync(token);
                    _ = Task.Run(() => handleClientAsync(client, token), token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                    // 일시적 소켓 오류 무시
                }
            }
        }

        // HTTP 요청 파싱 및 라우팅 처리
        private async Task handleClientAsync(TcpClient client, CancellationToken token)
        {
            bool keepAliveForSse = false;
            try
            {
                client.NoDelay = true;
                NetworkStream stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);

                string? requestLine = await reader.ReadLineAsync(token);
                if (string.IsNullOrWhiteSpace(requestLine)) return;

                // 나머지 HTTP 헤더 소비
                string? headerLine;
                while (!string.IsNullOrEmpty(headerLine = await reader.ReadLineAsync(token))) { }

                string[] parts = requestLine.Split(' ');
                if (parts.Length < 2) return;

                string rawPath = parts[1];
                int queryIndex = rawPath.IndexOf('?');
                string path = queryIndex >= 0 ? rawPath.Substring(0, queryIndex) : rawPath;

                if (path == "/" || path == "/index.html")
                {
                    await sendResponseAsync(stream, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(buildOverlayHtml()), "no-cache");
                }
                else if (path == "/events")
                {
                    keepAliveForSse = true;
                    await handleSseClientAsync(client, stream, token);
                }
                else if (path.StartsWith("/images/", StringComparison.Ordinal))
                {
                    await handleImageRequestAsync(stream, path);
                }
                else
                {
                    await sendResponseAsync(stream, "404 Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Not Found"), "no-cache");
                }
            }
            catch
            {
                // 클라이언트 연결 종료 무시
            }
            finally
            {
                if (!keepAliveForSse)
                {
                    try { client.Dispose(); } catch { }
                }
            }
        }

        // SSE 스트림 등록 및 초기 상태 전송
        private async Task handleSseClientAsync(TcpClient client, NetworkStream stream, CancellationToken token)
        {
            string headers =
                "HTTP/1.1 200 OK\r\n" +
                "Content-Type: text/event-stream; charset=utf-8\r\n" +
                "Cache-Control: no-cache\r\n" +
                "Connection: keep-alive\r\n" +
                "Access-Control-Allow-Origin: *\r\n\r\n";

            byte[] headerBytes = Encoding.ASCII.GetBytes(headers);
            await stream.WriteAsync(headerBytes, token);

            int catType;
            int frame;
            double angle;
            lock (stateLock)
            {
                catType = currentCatType;
                frame = currentFrame;
                angle = currentAngle;
            }

            byte[] initialPayload = buildSsePayload(catType, frame, angle);
            await stream.WriteAsync(initialPayload, token);
            await stream.FlushAsync(token);

            int clientId = Interlocked.Increment(ref nextClientId);
            sseClients[clientId] = stream;

            // 연결 유지: 클라이언트가 닫거나 서버가 중지될 때까지 대기
            byte[] buffer = new byte[1];
            try
            {
                while (!token.IsCancellationRequested)
                {
                    int read = await stream.ReadAsync(buffer, token);
                    if (read == 0) break;
                }
            }
            catch
            {
                // 연결 종료
            }
            finally
            {
                sseClients.TryRemove(clientId, out _);
                try { stream.Dispose(); } catch { }
                try { client.Dispose(); } catch { }
            }
        }

        // 고양이 이미지 파일 요청 처리 (/images/{catType}/{frame})
        private async Task handleImageRequestAsync(NetworkStream stream, string path)
        {
            string[] segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length != 3 ||
                !int.TryParse(segments[1], out int catType) || catType < 1 || catType > 6 ||
                !int.TryParse(segments[2], out int frame) || frame < 1 || frame > 10)
            {
                await sendResponseAsync(stream, "400 Bad Request", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Invalid image path"), "no-cache");
                return;
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string imagePath = Path.Combine(baseDir, "Images", $"Cat{catType}", $"frame_{frame}.png");
            if (!File.Exists(imagePath))
            {
                imagePath = Path.Combine(baseDir, "Images", $"frame_{frame}.png");
            }

            if (!File.Exists(imagePath))
            {
                await sendResponseAsync(stream, "404 Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Image not found"), "no-cache");
                return;
            }

            byte[] imageBytes = await File.ReadAllBytesAsync(imagePath);
            await sendResponseAsync(stream, "200 OK", "image/png", imageBytes, "public, max-age=3600");
        }

        // 일반 HTTP 응답 전송
        private static async Task sendResponseAsync(NetworkStream stream, string status, string contentType, byte[] body, string cacheControl)
        {
            string header =
                $"HTTP/1.1 {status}\r\n" +
                $"Content-Type: {contentType}\r\n" +
                $"Content-Length: {body.Length}\r\n" +
                $"Cache-Control: {cacheControl}\r\n" +
                "Connection: close\r\n\r\n";

            byte[] headerBytes = Encoding.ASCII.GetBytes(header);
            await stream.WriteAsync(headerBytes);
            await stream.WriteAsync(body);
            await stream.FlushAsync();
        }

        // SSE 이벤트 페이로드 생성
        private static byte[] buildSsePayload(int catType, int frame, double angle)
        {
            string angleText = angle.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            string json = $"{{\"catType\":{catType},\"frame\":{frame},\"angle\":{angleText}}}";
            return Encoding.UTF8.GetBytes($"data: {json}\n\n");
        }

        // OBS 브라우저 소스용 투명 HTML 페이지 생성
        private static string buildOverlayHtml()
        {
            return """
<!DOCTYPE html>
<html lang="ko">
<head>
<meta charset="utf-8">
<title>Dancing Cat Overlay</title>
<style>
  html, body {
    margin: 0;
    padding: 0;
    width: 100%;
    height: 100%;
    overflow: hidden;
    background: transparent;
  }
  #cat {
    width: 100%;
    height: 100%;
    object-fit: contain;
    transform-origin: center center;
    user-select: none;
    -webkit-user-drag: none;
  }
</style>
</head>
<body>
<img id="cat" alt="Dancing Cat" />
<script>
  const catImg = document.getElementById('cat');
  const preloadedSkins = {};
  let lastCatType = -1;
  let lastFrame = -1;

  // 스킨별 프레임 이미지를 미리 로드해 교체 시 깜빡임 방지
  function preloadSkin(catType) {
    if (preloadedSkins[catType]) return;
    const isRotation = catType >= 4 && catType <= 6;
    const count = isRotation ? 1 : 10;
    const urls = [];
    for (let i = 1; i <= count; i++) {
      const url = `/images/${catType}/${i}`;
      const img = new Image();
      img.src = url;
      urls.push(url);
    }
    preloadedSkins[catType] = urls;
  }

  function applyState(state) {
    const catType = state.catType;
    const isRotation = catType >= 4 && catType <= 6;
    const frameIndex = isRotation ? 1 : (state.frame + 1);

    if (catType !== lastCatType) {
      preloadSkin(catType);
    }

    if (catType !== lastCatType || frameIndex !== lastFrame) {
      catImg.src = `/images/${catType}/${frameIndex}`;
      lastCatType = catType;
      lastFrame = frameIndex;
    }

    catImg.style.transform = isRotation ? `rotate(${state.angle}deg)` : 'rotate(0deg)';
  }

  function connect() {
    const source = new EventSource('/events');
    source.onmessage = (event) => {
      try {
        applyState(JSON.parse(event.data));
      } catch (e) {}
    };
    source.onerror = () => {
      source.close();
      setTimeout(connect, 1000);
    };
  }

  connect();
</script>
</body>
</html>
""";
        }

        public void Dispose()
        {
            stop();
        }
    }
}

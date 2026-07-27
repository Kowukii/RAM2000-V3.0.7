using System;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace RAM100_PRISM_2.Services
{
    public class InternalSimulator
    {
        private CancellationTokenSource _cts;
        private TcpClient _client;
        private NetworkStream _stream;
        private volatile bool _isSampling = false;
        private readonly Random _random = new Random();
        private readonly IDataAcquisitionService _dataService;
        private readonly ILogService _logger;

        public bool IsRunning { get; private set; }

        public InternalSimulator(IDataAcquisitionService dataService, ILogService logger)
        {
            _dataService = dataService;
            _logger = logger;
        }

        public async Task<bool> StartAsync()
        {
            if (IsRunning) return false;
            
            // 检查硬件是否已连接
            if (_dataService.IsConnected)
            {
                _logger.Warn("硬件已连接，无法启动模拟器");
                return false;
            }

            IsRunning = true;
            _cts = new CancellationTokenSource();

            try
            {
                _client = new TcpClient();
                // 连接到本地监听端口
                await _client.ConnectAsync("127.0.0.1", 8234);
                _stream = _client.GetStream();

                _ = Task.Run(() => ListenToCommandsAsync(_cts.Token));
                return true;
            }
            catch (Exception ex)
            {
                _logger.Error($"模拟器连接失败: {ex.Message}");
                IsRunning = false;
                return false;
            }
        }

        public void Stop()
        {
            _isSampling = false;
            _cts?.Cancel();
            try { _stream?.Close(); } catch (Exception ex) { _logger?.Warn($"关闭模拟器流异常: {ex.Message}"); }
            try { _client?.Close(); } catch (Exception ex) { _logger?.Warn($"关闭模拟器客户端异常: {ex.Message}"); }
            IsRunning = false;
        }

        private async Task ListenToCommandsAsync(CancellationToken token)
        {
            byte[] buffer = new byte[1024];
            byte[] configResponse = { 0x55, 0xEE, 0x00, 0x05, 0x10, 0x01, 0x81, 0x22, 0xFC };
            byte[] startCmd = { 0x55, 0xEE, 0x00, 0x05, 0x10, 0x01, 0x24, 0x10, 0x8D };

            try
            {
                while (!token.IsCancellationRequested && _client.Connected)
                {
                    int read = await _stream.ReadAsync(buffer, 0, buffer.Length, token);
                    if (read == 0) break;

                    // 1. 响应配置指令
                    if (read == 18 && buffer[0] == 0x55 && buffer[1] == 0xEE)
                    {
                        await _stream.WriteAsync(configResponse, 0, configResponse.Length);
                    }
                    // 2. 响应开始指令
                    else if (buffer.Take(startCmd.Length).SequenceEqual(startCmd))
                    {
                        _isSampling = true;
                        _ = Task.Run(() => SendDataLoop(token));
                    }
                }
            }
            catch (OperationCanceledException) { /* 正常取消 */ }
            catch (Exception ex) { _logger?.Warn($"模拟器监听异常: {ex.Message}"); }
        }

        private async Task SendDataLoop(CancellationToken token)
        {
            double angle = 0;
            while (_isSampling && !token.IsCancellationRequested && _client.Connected)
            {
                byte[] frame = new byte[1032];
                frame[0] = 0x55; frame[1] = 0xEE;
                frame[2] = 0x04; frame[3] = 0x08; // Length 1028

                for (int i = 0; i < 128; i++)
                {
                    int offset = 7 + i * 8;
                    // 生成正弦波数据
                    short val = (short)(Math.Sin(angle) * 800 + _random.Next(-30, 30));
                    byte[] b = BitConverter.GetBytes(val);
                    frame[offset] = b[0]; frame[offset + 1] = b[1];
                    angle += 0.15;
                }

                try { await _stream.WriteAsync(frame, 0, frame.Length); } catch { break; }
                await Task.Delay(100);
            }
        }
    }
}
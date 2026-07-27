using MathNet.Numerics.IntegralTransforms;
using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 信号分析结果
    /// </summary>
    public class SignalAnalysisResult
    {
        public double DominantFrequency { get; set; }
        public double AmplitudeMm { get; set; }
        public double MaxAccelerationG { get; set; }
    }

    /// <summary>
    /// 环形缓冲区，用于存储最近的采样点
    /// </summary>
    public class RingBuffer
    {
        private readonly double[] _buffer;
        private int _head;
        private int _count;
        private readonly object _lock = new object();

        public int Capacity => _buffer.Length;
        public int Count
        {
            get { lock (_lock) return _count; }
        }

        public RingBuffer(int capacity)
        {
            _buffer = new double[capacity];
            _head = 0;
            _count = 0;
        }

        public void Add(double value)
        {
            lock (_lock)
            {
                _buffer[_head] = value;
                _head = (_head + 1) % _buffer.Length;
                if (_count < _buffer.Length) _count++;
            }
        }

        public void AddRange(double[] values)
        {
            lock (_lock)
            {
                for (int i = 0; i < values.Length; i++)
                {
                    _buffer[_head] = values[i];
                    _head = (_head + 1) % _buffer.Length;
                    if (_count < _buffer.Length) _count++;
                }
            }
        }

        /// <summary>
        /// 按时间顺序返回缓冲区内容（最老的在前）
        /// </summary>
        public double[] ToArray()
        {
            lock (_lock)
            {
                var result = new double[_count];
                if (_count < _buffer.Length)
                {
                    Array.Copy(_buffer, 0, result, 0, _count);
                }
                else
                {
                    // 缓冲区已满，从_head开始按顺序复制
                    for (int i = 0; i < _count; i++)
                    {
                        result[i] = _buffer[(_head + i) % _buffer.Length];
                    }
                }
                return result;
            }
        }
    }

    /// <summary>
    /// 信号分析服务：基于环形缓冲区的实时FFT频率分析和振幅计算
    /// 所有计算在后台线程执行，不阻塞UI
    /// </summary>
    public class SignalAnalysisService : IDisposable
    {
        private readonly RingBuffer _ringBuffer;
        private readonly double _sampleRate;
        private readonly int _fftSize;
        private readonly object _resultLock = new object();

        // 最新分析结果（通过lock线程安全读取）
        private double _dominantFrequency;
        private double _amplitudeMm;
        private double _maxAccelerationG;

        // 异步计算控制
        private CancellationTokenSource _cts;
        private Task _analysisTask;
        private volatile bool _isAnalyzing;

        // 分析间隔（毫秒）
        private readonly int _analysisIntervalMs;

        public double DominantFrequency { get { lock (_resultLock) return _dominantFrequency; } }
        public double AmplitudeMm { get { lock (_resultLock) return _amplitudeMm; } }
        public double MaxAccelerationG { get { lock (_resultLock) return _maxAccelerationG; } }
        public bool IsAnalyzing => _isAnalyzing;

        /// <param name="sampleRate">采样率(Hz)</param>
        /// <param name="fftSize">FFT窗口大小，必须是2的幂</param>
        /// <param name="analysisIntervalMs">分析计算间隔(毫秒)</param>
        public SignalAnalysisService(double sampleRate, int fftSize = 2048, int analysisIntervalMs = 100)
        {
            _sampleRate = sampleRate;
            _fftSize = fftSize;
            _analysisIntervalMs = analysisIntervalMs;
            _ringBuffer = new RingBuffer(fftSize);
        }

        /// <summary>
        /// 向环形缓冲区添加采样数据
        /// </summary>
        public void FeedData(double[] samples)
        {
            _ringBuffer.AddRange(samples);
        }

        /// <summary>
        /// 向环形缓冲区添加单个采样点
        /// </summary>
        public void FeedSample(double sample)
        {
            _ringBuffer.Add(sample);
        }

        /// <summary>
        /// 启动异步分析循环
        /// </summary>
        public void StartAnalysis()
        {
            if (_isAnalyzing) return;

            _cts = new CancellationTokenSource();
            _isAnalyzing = true;
            _analysisTask = Task.Run(() => AnalysisLoop(_cts.Token));
        }

        /// <summary>
        /// 停止分析
        /// </summary>
        public void StopAnalysis()
        {
            _isAnalyzing = false;
            _cts?.Cancel();
            try { _analysisTask?.Wait(TimeSpan.FromSeconds(2)); } catch { }
            _cts?.Dispose();
            _cts = null;
        }

        private async Task AnalysisLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    if (_ringBuffer.Count >= _fftSize / 2)
                    {
                        var data = _ringBuffer.ToArray();
                        var result = ComputeAnalysis(data);
                        lock (_resultLock)
                        {
                            _dominantFrequency = result.DominantFrequency;
                            _amplitudeMm = result.AmplitudeMm;
                            _maxAccelerationG = result.MaxAccelerationG;
                        }
                    }

                    await Task.Delay(_analysisIntervalMs, token);
                }
                catch (OperationCanceledException) { break; }
                catch { /* 计算异常不中断循环 */ }
            }
            _isAnalyzing = false;
        }

        /// <summary>
        /// 单次分析计算（同步，供外部直接调用）
        /// </summary>
        public SignalAnalysisResult ComputeSingleAnalysis(double[] data)
        {
            return ComputeAnalysis(data);
        }

        private SignalAnalysisResult ComputeAnalysis(double[] data)
        {
            var result = new SignalAnalysisResult();
            if (data.Length < 4) return result;

            // 去直流
            double mean = 0;
            for (int i = 0; i < data.Length; i++) mean += data[i];
            mean /= data.Length;

            var buffer = new double[data.Length];
            for (int i = 0; i < data.Length; i++) buffer[i] = data[i] - mean;

            // 计算最大加速度（绝对值）
            double maxAbs = 0;
            for (int i = 0; i < data.Length; i++)
            {
                double abs = Math.Abs(data[i]);
                if (abs > maxAbs) maxAbs = abs;
            }
            result.MaxAccelerationG = maxAbs;

            // FFT 求主频
            result.DominantFrequency = ComputeDominantFrequency(buffer, _sampleRate);

            // 振幅计算: A = a_max / (2πf)²，结果转mm
            result.AmplitudeMm = ComputeAmplitudeMm(maxAbs, result.DominantFrequency);

            return result;
        }

        /// <summary>
        /// FFT计算主频
        /// </summary>
        private double ComputeDominantFrequency(double[] buffer, double sampleRate)
        {
            int n = buffer.Length;

            // 应用Hann窗
            for (int i = 0; i < n; i++)
            {
                double hann = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (n - 1)));
                buffer[i] *= hann;
            }

            // FFT
            var complex = new Complex[n];
            for (int i = 0; i < n; i++)
                complex[i] = new Complex(buffer[i], 0);

            Fourier.Forward(complex, FourierOptions.Default);

            // 找正频率部分幅度最大值
            int halfN = n / 2;
            double maxMag = 0;
            int maxIdx = 1;

            for (int i = 1; i < halfN; i++)
            {
                double mag = complex[i].Magnitude;
                if (mag > maxMag)
                {
                    maxMag = mag;
                    maxIdx = i;
                }
            }

            return maxIdx * sampleRate / n;
        }

        /// <summary>
        /// 振幅计算: A = a_max / (2πf)²，转mm
        /// </summary>
        private double ComputeAmplitudeMm(double maxAccG, double frequency)
        {
            if (frequency <= 0 || maxAccG <= 0) return 0;

            double aMaxMps2 = maxAccG * 9.81;
            double omega = 2 * Math.PI * frequency;
            double ampM = aMaxMps2 / (omega * omega);
            return ampM * 1000;
        }

        public void Dispose()
        {
            StopAnalysis();
        }
    }
}

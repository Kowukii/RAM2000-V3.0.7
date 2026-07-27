using System;
using System.IO;
using System.IO.Ports;
using System.Management;
using System.ComponentModel;
using System.Text.Json;
using System.Threading.Tasks;
using Prism.Mvvm;

namespace RAM100_PRISM_2.Services
{
    public interface IMotorControlService : INotifyPropertyChanged, IDisposable
    {
        bool IsConnected { get; }
        bool IsRunning { get; }
        double CurrentFrequency { get; set; }
        double CurrentIntensity { get; set; }

        /// <summary>Ƶ������ (Hz)</summary>
        double MinFrequency { get; }
        /// <summary>Ƶ������ (Hz)</summary>
        double MaxFrequency { get; }
        /// <summary>ǿ������</summary>
        double MinIntensity { get; }
        /// <summary>ǿ������</summary>
        double MaxIntensity { get; }

        bool Connect();
        void Disconnect();
        bool Start();
        bool UpdateHardware();
        void Stop();
        void StopAndDisconnect();

        /// <summary>��֤Ƶ���Ƿ��������Χ��</summary>
        bool ValidateFrequency(double freq, out string errorMessage);
        /// <summary>��֤ǿ���Ƿ��������Χ��</summary>
        bool ValidateIntensity(double intensity, out string errorMessage);
        /// <summary>发送原始串口指令（供自定义电机协议使用）</summary>
        bool SendRawCommand(string command);
        void ResetToDefaults();
    }

    public class MotorConfig
    {

        //�Զ����ɣ���һ�����г���ʱ������ Debug �� Release Ŀ¼���Զ�����һ�� MotorConfig.json �ļ����������£�
        //
        //JSON
        //{
        //            "DefaultComPort": "COM4"
        //}
        //�߼����ȼ���
        //1. ���ȶ�ȡ MotorConfig.json �ж���� DefaultComPort��
        //2. ��������ļ��еĶ˿�Ϊ�գ���ͨ�� WMI ɨ���豸���������Ҵ��� "CH340" �����Ĵ�����Ϊ���ˡ�
        //�����ȱ�֤���û����ֶ�ָ���˿ڣ�Ҳ��δ����ʱ�Զ�ʶ��Ӳ�������ϼ��ã���
        //���ܣ�LoadConfig ֻ�� Service ���캯�������������ʱ��ִ��һ�Σ�����Ӱ�������е�ʵʱ�ԡ�
        public string DefaultComPort { get; set; } = "COM4";

        /// <summary>ǿ�ȵ���ֵ���������ӣ����ڽ�ǿ��ֵת��ΪӲ����ֵ����</summary>
        public double IntensityToAmplitudeFactor { get; set; } = 20;
    }

    public class MotorControlService : BindableBase, IMotorControlService
    {
        private SerialPort _serialPort;
        private bool _isRunning;
        private bool _isConnected;
        private MotorConfig _config;
        private readonly ILogService _logger;
        private readonly object _serialLock = new object();
        private bool _disposed = false;

        // Ӳ�����Ƴ���
        private const double FreqMin = 50.0;
        private const double FreqMax = 70.0;
        private const double IntensityMin = 0.0;
        private const double IntensityMax = 55.0;

        public bool IsConnected { get => _isConnected; private set => SetProperty(ref _isConnected, value); }
        public bool IsRunning { get => _isRunning; private set => SetProperty(ref _isRunning, value); }

        public double MinFrequency => FreqMin;
        public double MaxFrequency => FreqMax;
        public double MinIntensity => IntensityMin;
        public double MaxIntensity => IntensityMax;

        private double _currentFrequency = 66.0;

        public double CurrentFrequency
        {
            get => _currentFrequency;
            // ʹ�� SetProperty����ֵ�ı�ʱ���Զ����� PropertyChanged �¼�
            
            set => SetProperty(ref _currentFrequency, value);
        }

        private double _currentIntensity = 1.0;
        public double CurrentIntensity
        {
            get => _currentIntensity;
            set
            {
                if (value > IntensityMax)
                {
                    _logger?.Error($"CurrentIntensity ����ֵ {value} ����������ƣ��Ѿܾ�����");
                    return;
                }
                SetProperty(ref _currentIntensity, value);
            }
        }
        public void ResetToDefaults()
        {
            CurrentIntensity = 1.0;
        }



        public MotorControlService(ILogService logger)
        {
            _logger = logger;
            LoadConfig();
        }

        private void LoadConfig()
        {
            string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configs/MotorConfig.json");
            try
            {
                if (File.Exists(configPath))
                {
                    string jsonString = File.ReadAllText(configPath);
                    _config = JsonSerializer.Deserialize<MotorConfig>(jsonString);
                }
                else
                {
                    _config = new MotorConfig();
                    var options = new JsonSerializerOptions { WriteIndented = true };
                    string jsonString = JsonSerializer.Serialize(_config, options);
                    Directory.CreateDirectory(Path.GetDirectoryName(configPath));
                    File.WriteAllText(configPath, jsonString);
                }
            }
            catch (Exception ex)
            {
                _logger.Error($"���ص������ʧ��: {ex.Message}", ex);
                _config = new MotorConfig(); // ʹ��Ĭ��ֵ
            }
        }

        public bool Connect()
        {
            if (IsConnected) return true;
            try
            {
                // ����ʹ�������ļ���� DefaultComPort
                string comPort = _config.DefaultComPort;
                

                // ��������ļ�Ϊ�գ������Զ����� CH340
                if (string.IsNullOrEmpty(comPort))
                {
                    comPort = GetComPort("CH340");
                    _logger.Info($"�����ļ��˿�Ϊ�գ��Զ�ɨ��CH340�豸: {(string.IsNullOrEmpty(comPort) ? "δ�ҵ�" : comPort)}");
                }

                lock (_serialLock)
                {
                    _serialPort = new SerialPort(comPort, 9600, Parity.None, 8, StopBits.One);
                    _serialPort.Open();
                }
                IsConnected = true;
                _logger.Info($"��������ӵ��˿�: {comPort}");
                return true;
            }
            catch (Exception ex)
            {
                _logger.Error($"�������ʧ�� ({_config?.DefaultComPort}): {ex.Message}", ex);
                return false;
            }
        }

        public void Disconnect()
        {
            Stop();
            lock (_serialLock)
            {
                if (_serialPort != null)
                {
                    if (_serialPort.IsOpen) _serialPort.Close();
                    _serialPort.Dispose();
                    _serialPort = null;
                }
            }
            IsConnected = false;
            _logger.Info("����ѶϿ�����");
        }

        public bool Start()
        {
            if (!Connect()) return false;
            try
            {
                ushort nFreq = (ushort)(CurrentFrequency * 200);
                ushort nAmp = (ushort)(CurrentIntensity * (_config?.IntensityToAmplitudeFactor ?? 8.8));

                lock (_serialLock)
                {
                    if (_serialPort == null || !_serialPort.IsOpen) return false;
                    _serialPort.WriteLine($"s r0x99 {nFreq}");
                    _serialPort.WriteLine($"s r0x9a {nAmp}");
                    _serialPort.WriteLine("s r0x24 4");
                }

                IsRunning = true;
                _logger.Info($"��������: Ƶ��={CurrentFrequency}Hz, ǿ��={CurrentIntensity}");
                return true;
            }
            catch (Exception ex)
            {
                _logger.Error($"������ʧ��: {ex.Message}", ex);
                return false;
            }
        }

        public bool UpdateHardware()
        {
            if (!IsRunning) return false;
            try
            {
                ushort nFreq = (ushort)(CurrentFrequency * 200);
                ushort nAmp = (ushort)(CurrentIntensity * (_config?.IntensityToAmplitudeFactor ?? 8.8));

                lock (_serialLock)
                {
                    if (_serialPort == null || !_serialPort.IsOpen) return false;
                    _serialPort.WriteLine($"s r0x99 {nFreq}");
                    _serialPort.WriteLine($"s r0x9a {nAmp}");
                    _serialPort.WriteLine("s r0x24 4");
                }
                return true;
            }
            catch (Exception ex)
            {
                _logger.Error($"�����������ʧ��: {ex.Message}", ex);
                return false;
            }
        }

        public void Stop()
        {
            // ��������״̬�����ȴ�Ӳ����Ӧ
            IsRunning = false;

            // �ں�̨�̷߳���ָֹͣ�������UI
            Task.Run(() =>
            {
                lock (_serialLock)
                {
                    if (_serialPort != null && _serialPort.IsOpen)
                    {
                        try { _serialPort.WriteLine("s r0x9a 0"); }
                        catch (Exception ex) { _logger?.Warn($"���ָֹͣ���ʧ��: {ex.Message}"); }
                    }
                }
            });
        }

        public void StopAndDisconnect()
        {
            Stop();
            Disconnect();
        }

        public bool ValidateFrequency(double freq, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (freq < FreqMin || freq > FreqMax)
            {
                errorMessage = $"Ƶ�ʱ����� {FreqMin}-{FreqMax} Hz ��Χ��";
                return false;
            }
            return true;
        }

        public bool ValidateIntensity(double intensity, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (intensity < IntensityMin || intensity > IntensityMax)
            {
                errorMessage = $"ǿ�ȱ����� {IntensityMin}-{IntensityMax} ��Χ��";
                return false;
            }
            return true;
        }

        public bool SendRawCommand(string command)
        {
            lock (_serialLock)
            {
                if (_serialPort == null || !_serialPort.IsOpen)
                {
                    _logger?.Warn("����ԭʼָ��ʧ��: ����δ����");
                    return false;
                }
                try
                {
                    _serialPort.WriteLine(command);
                    return true;
                }
                catch (Exception ex)
                {
                    _logger?.Error($"����ԭʼָ��ʧ��: {ex.Message}");
                    return false;
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopAndDisconnect();
        }

        private string GetComPort(string keyword)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_PnPEntity WHERE Caption LIKE '%(COM%'"))
                {
                    foreach (var device in searcher.Get())
                    {
                        string caption = device["Caption"]?.ToString();
                        if (caption != null && caption.Contains(keyword))
                        {
                            var match = System.Text.RegularExpressions.Regex.Match(caption, @"\((COM\d+)\)");
                            if (match.Success) return match.Groups[1].Value;
                        }
                    }
                }
            }
            catch (Exception ex) { _logger?.Warn($"ɨ��COM��ʧ��: {ex.Message}"); }
            return null;
        }
    }
}

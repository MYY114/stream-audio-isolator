using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace StreamAudioIsolator.Audio;

/// <summary>
/// 把「直播采集端点」上正在播放的声音实时回放到耳机。
/// 没有这个环节，切到直播模式后你自己就听不到游戏声了。
/// </summary>
public sealed class MonitorPump : IDisposable
{
    private readonly object _gate = new();
    private readonly Stopwatch _levelClock = Stopwatch.StartNew();

    private MMDeviceEnumerator? _enumerator;
    private MMDevice? _captureDevice;
    private MMDevice? _renderDevice;
    private WasapiLoopbackCapture? _capture;
    private WasapiOut? _output;
    private BufferedWaveProvider? _buffer;
    private volatile bool _running;

    public event EventHandler<float>? LevelChanged;
    public event EventHandler<string>? Faulted;

    public bool IsRunning => _running;

    public bool Start(string broadcastDeviceId, string monitorDeviceId, int latencyMs = 60)
    {
        Stop();

        try
        {
            _enumerator = new MMDeviceEnumerator();
            _captureDevice = _enumerator.GetDevice(broadcastDeviceId);
            _renderDevice = _enumerator.GetDevice(monitorDeviceId);

            if (_captureDevice.DataFlow != DataFlow.Render || _renderDevice.DataFlow != DataFlow.Render)
            {
                Faulted?.Invoke(this, "端点类型不正确：两个端点都必须是播放设备。");
                Stop();
                return false;
            }

            var capture = new WasapiLoopbackCapture(_captureDevice);
            var buffer = new BufferedWaveProvider(capture.WaveFormat)
            {
                BufferDuration = TimeSpan.FromMilliseconds(500),
                DiscardOnBufferOverflow = true,
                ReadFully = true
            };

            WaveFormat targetFormat;
            using (var client = _renderDevice.AudioClient)
            {
                targetFormat = client.MixFormat;
            }

            ISampleProvider chain = buffer.ToSampleProvider();

            if (chain.WaveFormat.Channels != targetFormat.Channels)
            {
                chain = targetFormat.Channels == 1
                    ? new StereoToMonoSampleProvider(chain)
                    : new MonoToStereoSampleProvider(chain);
            }

            if (chain.WaveFormat.SampleRate != targetFormat.SampleRate)
            {
                chain = new WdlResamplingSampleProvider(chain, targetFormat.SampleRate);
            }

            IWaveProvider waveProvider;
            if (targetFormat.Encoding == WaveFormatEncoding.IeeeFloat)
            {
                waveProvider = new SampleToWaveProvider(chain);
            }
            else if (targetFormat.BitsPerSample == 24)
            {
                waveProvider = new SampleToWaveProvider24(chain);
            }
            else
            {
                waveProvider = new SampleToWaveProvider16(chain);
            }

            var output = new WasapiOut(_renderDevice, AudioClientShareMode.Shared, true, latencyMs);
            output.Init(waveProvider);

            capture.DataAvailable += OnDataAvailable;
            capture.RecordingStopped += OnRecordingStopped;
            output.PlaybackStopped += OnPlaybackStopped;

            output.Play();
            capture.StartRecording();

            lock (_gate)
            {
                _capture = capture;
                _buffer = buffer;
                _output = output;
                _running = true;
            }

            return true;
        }
        catch (Exception ex)
        {
            Faulted?.Invoke(this, $"监听回放启动失败：{ex.Message}");
            Stop();
            return false;
        }
    }

    public void Stop()
    {
        WasapiLoopbackCapture? capture;
        WasapiOut? output;
        lock (_gate)
        {
            capture = _capture;
            output = _output;
            _capture = null;
            _output = null;
            _buffer = null;
            _running = false;
        }

        if (capture is not null)
        {
            try
            {
                capture.DataAvailable -= OnDataAvailable;
                capture.RecordingStopped -= OnRecordingStopped;
                capture.StopRecording();
            }
            catch
            {
            }

            try
            {
                capture.Dispose();
            }
            catch
            {
            }
        }

        if (output is not null)
        {
            try
            {
                output.PlaybackStopped -= OnPlaybackStopped;
                output.Stop();
            }
            catch
            {
            }

            try
            {
                output.Dispose();
            }
            catch
            {
            }
        }

        try
        {
            _captureDevice?.Dispose();
        }
        catch
        {
        }

        try
        {
            _renderDevice?.Dispose();
        }
        catch
        {
        }

        try
        {
            _enumerator?.Dispose();
        }
        catch
        {
        }

        _captureDevice = null;
        _renderDevice = null;
        _enumerator = null;
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        var buffer = _buffer;
        if (buffer is null || e.BytesRecorded <= 0)
        {
            return;
        }

        try
        {
            buffer.AddSamples(e.Buffer, 0, e.BytesRecorded);

            if (_levelClock.ElapsedMilliseconds >= 60)
            {
                _levelClock.Restart();
                var peak = ReadPeak(e.Buffer, e.BytesRecorded);
                LevelChanged?.Invoke(this, peak);
            }
        }
        catch
        {
            // 缓冲区在停止过程中可能已经失效
        }
    }

    private static float ReadPeak(byte[] data, int bytes)
    {
        var peak = 0f;
        var step = 4 * 32; // 抽样，别在音频线程里做全量扫描
        for (var i = 0; i + 4 <= bytes; i += step)
        {
            var sample = BitConverter.ToSingle(data, i);
            if (float.IsNaN(sample))
            {
                continue;
            }

            var abs = Math.Abs(sample);
            if (abs > peak)
            {
                peak = abs;
            }
        }

        return Math.Min(peak, 1f);
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        _running = false;
        if (e.Exception is not null)
        {
            Faulted?.Invoke(this, $"采集已停止：{e.Exception.Message}");
        }
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null)
        {
            Faulted?.Invoke(this, $"回放已停止：{e.Exception.Message}");
        }
    }

    public void Dispose()
    {
        Stop();
    }
}

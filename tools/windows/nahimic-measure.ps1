# Ananke Linux - one-off measurement of Nahimic on the Legion 5 15AHP10.
#
# Plays test signals to the default output (the built-in speakers) and
# records them back through WASAPI loopback, once per Nahimic profile, so
# Ananke Linux can rebuild the profiles from measurements instead of from
# Nahimic's code. Nothing is installed.
#
# Safety, in this order:
#   1. the measuring code is compiled before anything is changed; if that
#      fails the script stops having touched nothing;
#   2. the Nahimic profile settings, the volume and the mute state are saved;
#   3. the first, silent version showed loopback records before Nahimic
#      while muted. This version asks, then plays a 6-second probe at 8%
#      volume (not muted) and checks whether Nahimic shows up; only then
#      does it ask before measuring the four profiles at 8%;
#   4. the original profile, volume and mute are restored in a finally block,
#      also after an error or Ctrl+C.
#
# Run from an administrator PowerShell, with headphones unplugged:
#   powershell -ExecutionPolicy Bypass -File .\nahimic-measure.ps1
# Results go to C:\Users\Public\AnankeMeasure. Afterwards use Restart (not
# Shut down) to go back to Fedora, so Windows writes everything to disk.

param([string]$Out = "C:\Users\Public\AnankeMeasure")

$ErrorActionPreference = "Stop"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host "Run this from an administrator PowerShell." -ForegroundColor Red
    exit 1
}

$code = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AnankeMeasure
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(uint frames, out IntPtr data);
        [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    public class Segment
    {
        public string Kind; public double Freq; public double Level; public long Start; public long Frames; public string Channels;
    }

    public static class Audio
    {
        const int Render = 0, Console = 0, SharedMode = 0, Loopback = 0x00020000, ClsCtxAll = 23;
        static readonly Guid FloatSubtype = new Guid("00000003-0000-0010-8000-00aa00389b71");

        static void Check(int hr, string what)
        {
            if (hr < 0) throw new InvalidOperationException(what + " failed, HRESULT 0x" + hr.ToString("X8"));
        }

        static IMMDevice Speakers()
        {
            IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            IMMDevice device;
            Check(enumerator.GetDefaultAudioEndpoint(Render, Console, out device), "Default output");
            return device;
        }

        public static string DeviceId()
        {
            string id;
            Check(Speakers().GetId(out id), "Device id");
            return id;
        }

        static IAudioEndpointVolume Volume()
        {
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            object o;
            Check(Speakers().Activate(ref iid, ClsCtxAll, IntPtr.Zero, out o), "Endpoint volume");
            return (IAudioEndpointVolume)o;
        }

        public static float GetVolume() { float v; Check(Volume().GetMasterVolumeLevelScalar(out v), "Get volume"); return v; }
        public static void SetVolume(float v) { Guid g = Guid.Empty; Check(Volume().SetMasterVolumeLevelScalar(v, ref g), "Set volume"); }
        public static bool GetMute() { bool m; Check(Volume().GetMute(out m), "Get mute"); return m; }
        public static void SetMute(bool m) { Guid g = Guid.Empty; Check(Volume().SetMute(m, ref g), "Set mute"); }

        static IAudioClient Client(out IntPtr format, out int rate, out int channels)
        {
            Guid iid = typeof(IAudioClient).GUID;
            object o;
            Check(Speakers().Activate(ref iid, ClsCtxAll, IntPtr.Zero, out o), "Audio client");
            IAudioClient client = (IAudioClient)o;
            Check(client.GetMixFormat(out format), "Mix format");
            ushort tag = (ushort)Marshal.ReadInt16(format, 0);
            channels = Marshal.ReadInt16(format, 2);
            rate = Marshal.ReadInt32(format, 4);
            int bits = Marshal.ReadInt16(format, 14);
            bool isFloat = tag == 3;
            if (tag == 0xFFFE)
            {
                byte[] sub = new byte[16];
                Marshal.Copy(new IntPtr(format.ToInt64() + 24), sub, 0, 16);
                isFloat = new Guid(sub) == FloatSubtype;
            }
            if (!isFloat || bits != 32) throw new InvalidOperationException("The shared mix format is not 32-bit float");
            return client;
        }

        public static int MixRate()
        {
            IntPtr f; int rate, channels;
            Client(out f, out rate, out channels);
            Marshal.FreeCoTaskMem(f);
            return rate;
        }

        // Plays stereo samples (interleaved L R) and returns what loopback
        // recorded, also interleaved stereo.
        public static float[] PlayAndRecord(float[] stereo)
        {
            IntPtr renderFormat, captureFormat; int rate, channels, rate2, channels2;
            IAudioClient render = Client(out renderFormat, out rate, out channels);
            IAudioClient capture = Client(out captureFormat, out rate2, out channels2);
            try
            {
                Check(render.Initialize(SharedMode, 0, 2000000, 0, renderFormat, IntPtr.Zero), "Render initialise");
                Check(capture.Initialize(SharedMode, Loopback, 2000000, 0, captureFormat, IntPtr.Zero), "Loopback initialise");
                uint bufferFrames;
                Check(render.GetBufferSize(out bufferFrames), "Buffer size");
                Guid renderIid = typeof(IAudioRenderClient).GUID, captureIid = typeof(IAudioCaptureClient).GUID;
                object ro, co;
                Check(render.GetService(ref renderIid, out ro), "Render service");
                Check(capture.GetService(ref captureIid, out co), "Capture service");
                IAudioRenderClient renderClient = (IAudioRenderClient)ro;
                IAudioCaptureClient captureClient = (IAudioCaptureClient)co;

                long total = stereo.Length / 2, written = 0;
                List<float> recorded = new List<float>((int)(total * 2 + rate));
                float[] chunk = new float[(int)bufferFrames * channels];
                Check(capture.Start(), "Loopback start");
                Check(render.Start(), "Render start");
                DateTime tailEnd = DateTime.MaxValue;
                while (DateTime.Now < tailEnd)
                {
                    uint padding;
                    Check(render.GetCurrentPadding(out padding), "Padding");
                    uint room = bufferFrames - padding;
                    long n = Math.Min(room, total - written);
                    if (n > 0)
                    {
                        IntPtr data;
                        Check(renderClient.GetBuffer((uint)n, out data), "Render buffer");
                        for (long i = 0; i < n; i++)
                            for (int c = 0; c < channels; c++)
                                chunk[i * channels + c] = c < 2 ? stereo[(written + i) * 2 + c] : 0f;
                        Marshal.Copy(chunk, 0, data, (int)n * channels);
                        Check(renderClient.ReleaseBuffer((uint)n, 0), "Render release");
                        written += n;
                    }
                    if (written == total && padding == 0 && tailEnd == DateTime.MaxValue) tailEnd = DateTime.Now.AddMilliseconds(400);

                    uint packet;
                    Check(captureClient.GetNextPacketSize(out packet), "Packet size");
                    while (packet > 0)
                    {
                        IntPtr data; uint frames, flags; ulong position, qpc;
                        Check(captureClient.GetBuffer(out data, out frames, out flags, out position, out qpc), "Loopback buffer");
                        float[] block = new float[(int)frames * channels2];
                        if ((flags & 2) == 0) Marshal.Copy(data, block, 0, block.Length);
                        for (int i = 0; i < frames; i++) { recorded.Add(block[i * channels2]); recorded.Add(channels2 > 1 ? block[i * channels2 + 1] : block[i * channels2]); }
                        Check(captureClient.ReleaseBuffer(frames), "Loopback release");
                        Check(captureClient.GetNextPacketSize(out packet), "Packet size");
                    }
                    Thread.Sleep(3);
                }
                render.Stop();
                capture.Stop();
                return recorded.ToArray();
            }
            finally
            {
                Marshal.FreeCoTaskMem(renderFormat);
                Marshal.FreeCoTaskMem(captureFormat);
            }
        }

        public static void WriteWav(string path, float[] stereo, int rate)
        {
            using (BinaryWriter w = new BinaryWriter(File.Create(path)))
            {
                int dataBytes = stereo.Length * 4;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataBytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)3); w.Write((short)2);
                w.Write(rate); w.Write(rate * 8); w.Write((short)8); w.Write((short)32);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataBytes);
                foreach (float s in stereo) w.Write(s);
            }
        }

        public static double PeakDb(float[] stereo)
        {
            double peak = 0;
            foreach (float s in stereo) peak = Math.Max(peak, Math.Abs(s));
            return 20 * Math.Log10(Math.Max(peak, 1e-9));
        }

        // The test programme: a 1 kHz check tone, or the full programme with
        // tones, level staircases, a level jump and left/right sweeps.
        public static float[] Programme(int rate, bool full, List<Segment> schedule) { return Programme(rate, full ? 1 : 0, schedule); }

        // Gain of each tone segment in dB, left channel, with the recording
        // aligned on the first sample above the onset threshold.
        public static double[] ToneGainsDb(float[] input, float[] recorded, List<Segment> schedule)
        {
            // Thresholds relative to each signal's own peak: with the volume
            // applied before loopback the recording can be far quieter.
            double inPeak = 0, recPeak = 0;
            for (long i = 0; i < input.Length / 2; i++) inPeak = Math.Max(inPeak, Math.Abs(input[2 * i]));
            for (long i = 0; i < recorded.Length / 2; i++) recPeak = Math.Max(recPeak, Math.Abs(recorded[2 * i]));
            long inOnset = -1, recOnset = -1;
            for (long i = 0; i < input.Length / 2; i++) if (Math.Abs(input[2 * i]) > 0.3 * inPeak) { inOnset = i; break; }
            if (recPeak > 1e-7)
                for (long i = 0; i < recorded.Length / 2; i++) if (Math.Abs(recorded[2 * i]) > 0.05 * recPeak) { recOnset = i; break; }
            double[] gains = new double[schedule.Count];
            for (int k = 0; k < schedule.Count; k++)
            {
                if (inOnset < 0 || recOnset < 0) { gains[k] = double.NaN; continue; }
                Segment g = schedule[k];
                long from = g.Start + g.Frames / 5, to = g.Start + g.Frames * 4 / 5, shift = recOnset - inOnset;
                double a = 0, b = 0;
                for (long i = from; i < to; i++)
                {
                    double x = input[2 * i];
                    long j = i + shift;
                    double y = (j >= 0 && 2 * j < recorded.Length) ? recorded[2 * j] : 0;
                    a += x * x; b += y * y;
                }
                gains[k] = 10 * Math.Log10(Math.Max(b, 1e-20) / Math.Max(a, 1e-20));
            }
            return gains;
        }

        // mode 0: 1 kHz check tone; 1: full programme; 2: short probe.
        public static float[] Programme(int rate, int mode, List<Segment> schedule)
        {
            List<float> s = new List<float>();
            Action<double> silence = delegate(double sec) { int n = (int)(rate * sec); for (int i = 0; i < 2 * n; i++) s.Add(0f); };
            Action<string, double, double, double, string> tone = delegate(string kind, double f, double db, double sec, string ch)
            {
                int n = (int)(rate * sec), fade = rate / 200;
                double a = Math.Pow(10, db / 20);
                schedule.Add(new Segment { Kind = kind, Freq = f, Level = db, Start = s.Count / 2, Frames = n, Channels = ch });
                for (int i = 0; i < n; i++)
                {
                    double env = Math.Min(1.0, Math.Min(i, n - 1 - i) / (double)fade);
                    float v = (float)(a * env * Math.Sin(2 * Math.PI * f * i / rate));
                    s.Add(ch == "R" ? 0f : v); s.Add(ch == "L" ? 0f : v);
                }
            };
            silence(0.5);
            if (mode == 0) { tone("check", 1000, -20, 1.0, "LR"); silence(0.5); return s.ToArray(); }
            if (mode == 2)
            {
                foreach (double f in new double[] { 1000, 4000, 400, 10000 }) { tone("probe", f, -30, 1.0, "LR"); silence(0.5); }
                return s.ToArray();
            }
            double[] thirds = { 31.5, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500, 16000 };
            foreach (double f in thirds) { tone("tone", f, -30, 0.3, "LR"); silence(0.05); }
            double[] steps = { 63, 125, 250, 500, 1000, 2000, 4000, 8000 };
            double[] levels = { -40, -30, -20, -12, -6, -3, 0 };
            foreach (double f in steps) foreach (double db in levels) { tone("level", f, db, 0.4, "LR"); silence(0.05); }
            tone("jump-low", 1000, -30, 1.0, "LR"); tone("jump-high", 1000, 0, 1.5, "LR"); tone("jump-back", 1000, -30, 1.5, "LR"); silence(0.3);
            foreach (string ch in new string[] { "L", "R" })
            {
                int n = rate * 3; double a = Math.Pow(10, -24 / 20.0), f1 = 20, f2 = 20000, k = Math.Log(f2 / f1);
                schedule.Add(new Segment { Kind = "sweep", Freq = 0, Level = -24, Start = s.Count / 2, Frames = n, Channels = ch });
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)rate, T = 3.0;
                    double env = Math.Min(1.0, Math.Min(i, n - 1 - i) / (double)(rate / 100));
                    float v = (float)(a * env * Math.Sin(2 * Math.PI * f1 * T / k * (Math.Exp(t / T * k) - 1)));
                    s.Add(ch == "L" ? v : 0f); s.Add(ch == "R" ? v : 0f);
                }
                silence(0.7);
            }
            silence(0.5);
            return s.ToArray();
        }

        public static void WriteSchedule(string path, List<Segment> schedule)
        {
            StringBuilder b = new StringBuilder("kind,freq,level_db,start,frames,channels\n");
            foreach (Segment g in schedule)
                b.Append(g.Kind + "," + g.Freq.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                         g.Level.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," + g.Start + "," + g.Frames + "," + g.Channels + "\n");
            File.WriteAllText(path, b.ToString());
        }
    }
}
'@

# 1. Compile first. A failure here changes nothing.
Add-Type -TypeDefinition $code -Language CSharp

$nahimic = "HKLM:\SOFTWARE\Nahimic\NahimicAPO4\A-Volute.Nahimic\NahimicSettings\Applications"
$profiles = [ordered]@{
    "Music"  = "{77F15D10-D6B9-11E7-8F1A-0800200C9A66}"
    "Movie"  = "{77F15D11-D6B9-11E7-8F1A-0800200C9A66}"
    "Gaming" = "{77F18421-D6B9-11E7-8F1A-0800200C9A66}"
    "Calls"  = "{77F18420-D6B9-11E7-8F1A-0800200C9A66}"
}
if (-not (Test-Path $nahimic)) { Write-Host "Nahimic settings not found; nothing changed." -ForegroundColor Red; exit 1 }

function Read-Value($path, $name) {
    $item = Get-ItemProperty -Path $path -Name $name -ErrorAction SilentlyContinue
    if ($null -eq $item) { return $null }
    return $item.$name
}
function Restore-Value($path, $name, $value, $kind) {
    if ($null -eq $value) { Remove-ItemProperty -Path $path -Name $name -ErrorAction SilentlyContinue }
    else { Set-ItemProperty -Path $path -Name $name -Value $value -Type $kind }
}
# Before every silent run: mute, and refuse to play unless Windows reports it.
function Assert-Muted {
    [AnankeMeasure.Audio]::SetMute($true)
    if (-not [AnankeMeasure.Audio]::GetMute()) { throw "Windows did not confirm mute; stopping before playing anything" }
}
function Restart-Nahimic {
    Restart-Service -Name NahimicService -Force
    (Get-Service -Name NahimicService).WaitForStatus("Running", [TimeSpan]::FromSeconds(20))
    Start-Sleep -Seconds 3
}

Write-Host "Ananke Nahimic measurement" -ForegroundColor Cyan
Write-Host "Output device: $([AnankeMeasure.Audio]::DeviceId())"
$answer = Read-Host "Nothing in the headphone jack and the built-in speakers are the default output? [y/N]"
if ($answer -ne "y") { Write-Host "Stopped; nothing changed."; exit 0 }

New-Item -ItemType Directory -Force -Path $Out | Out-Null
$rate = [AnankeMeasure.Audio]::MixRate()

# 2. Save the original state.
$saved = @{
    Use     = Read-Value $nahimic "UseGlobalProfile"
    Global  = Read-Value $nahimic "GlobalProfileId"
    Default = Read-Value "$nahimic\Default" "ProfileId"
    Volume  = [AnankeMeasure.Audio]::GetVolume()
    Mute    = [AnankeMeasure.Audio]::GetMute()
}
$log = New-Object System.Collections.Generic.List[string]
$log.Add("rate=$rate original_volume=$($saved.Volume) original_mute=$($saved.Mute) original_profile=$($saved.Global)/$($saved.Default) use_global=$($saved.Use)")

try {
    # 3. Short probe, not muted, at 8%: is Nahimic visible in loopback?
    #    The silent run of the first version recorded the signal unprocessed.
    $low = [float]0.08
    function Set-LowVolume {
        [AnankeMeasure.Audio]::SetVolume($low)
        [AnankeMeasure.Audio]::SetMute($false)
        if ([AnankeMeasure.Audio]::GetVolume() -gt 0.09) { throw "Volume is above 8%; stopping before playing anything" }
    }
    Write-Host "Short probe: about 6 seconds of faint tones at 8% volume." -ForegroundColor Yellow
    $answer = Read-Host "Play the probe? [y/N]"
    if ($answer -ne "y") { throw "Stopped by the user before the probe" }

    Set-ItemProperty -Path $nahimic -Name "UseGlobalProfile" -Value 1 -Type DWord
    Set-ItemProperty -Path $nahimic -Name "GlobalProfileId" -Value $profiles["Music"] -Type String
    if (Test-Path "$nahimic\Default") { Set-ItemProperty -Path "$nahimic\Default" -Name "ProfileId" -Value $profiles["Music"] -Type String }
    Restart-Nahimic
    $probeSchedule = New-Object System.Collections.Generic.List[AnankeMeasure.Segment]
    $probe = [AnankeMeasure.Audio]::Programme($rate, 2, $probeSchedule)
    Set-LowVolume
    $probeRecorded = [AnankeMeasure.Audio]::PlayAndRecord($probe)
    [AnankeMeasure.Audio]::WriteWav("$Out\probe_Music_v008.wav", $probeRecorded, $rate)
    $gains = [AnankeMeasure.Audio]::ToneGainsDb($probe, $probeRecorded, $probeSchedule)
    $text = "probe gains dB (1k, 4k, 400, 10k): " + (($gains | ForEach-Object { [math]::Round($_, 2) }) -join ", ")
    $log.Add($text); Write-Host $text
    $visible = ($gains[1] - $gains[0]) -gt 6
    $log.Add("nahimic visible=$visible (4 kHz minus 1 kHz = $([math]::Round($gains[1] - $gains[0], 2)) dB)")
    if (-not $visible) {
        Write-Host "Nahimic is not visible in loopback even when not muted: stopping here." -ForegroundColor Yellow
    } else {
        Write-Host "Nahimic is visible in loopback." -ForegroundColor Green
        $answer = Read-Host "Measure the 4 profiles at 8% volume (about 4 minutes of faint tones)? [y/N]"
        if ($answer -eq "y") {
            $schedule = New-Object System.Collections.Generic.List[AnankeMeasure.Segment]
            $signal = [AnankeMeasure.Audio]::Programme($rate, 1, $schedule)
            [AnankeMeasure.Audio]::WriteWav("$Out\programme.wav", $signal, $rate)
            [AnankeMeasure.Audio]::WriteSchedule("$Out\schedule.csv", $schedule)
            foreach ($name in $profiles.Keys) {
                Write-Host "Profile $name..." -ForegroundColor Cyan
                Set-ItemProperty -Path $nahimic -Name "UseGlobalProfile" -Value 1 -Type DWord
                Set-ItemProperty -Path $nahimic -Name "GlobalProfileId" -Value $profiles[$name] -Type String
                if (Test-Path "$nahimic\Default") { Set-ItemProperty -Path "$nahimic\Default" -Name "ProfileId" -Value $profiles[$name] -Type String }
                Restart-Nahimic
                Set-LowVolume
                $recorded = [AnankeMeasure.Audio]::PlayAndRecord($signal)
                $file = "{0}_v008.wav" -f $name
                [AnankeMeasure.Audio]::WriteWav("$Out\$file", $recorded, $rate)
                $log.Add("$file peak $([math]::Round([AnankeMeasure.Audio]::PeakDb($recorded),2)) dBFS")
                Write-Host "  $file"
            }
        }
    }
    $log.Add("completed")
    Write-Host "Done." -ForegroundColor Green
}
catch {
    $log.Add("error: $($_.Exception.Message)")
    Write-Host "Error: $($_.Exception.Message)" -ForegroundColor Red
}
finally {
    # 4. Put everything back as it was.
    Restore-Value $nahimic "UseGlobalProfile" $saved.Use DWord
    Restore-Value $nahimic "GlobalProfileId" $saved.Global String
    if (Test-Path "$nahimic\Default") { Restore-Value "$nahimic\Default" "ProfileId" $saved.Default String }
    try { Restart-Nahimic } catch { $log.Add("restart after restore failed: $($_.Exception.Message)") }
    [AnankeMeasure.Audio]::SetVolume([float]$saved.Volume)
    [AnankeMeasure.Audio]::SetMute([bool]$saved.Mute)
    $log.Add("restored profile=$(Read-Value $nahimic 'GlobalProfileId')/$(Read-Value "$nahimic\Default" 'ProfileId') volume=$([AnankeMeasure.Audio]::GetVolume()) mute=$([AnankeMeasure.Audio]::GetMute())")
    $log | Set-Content -Path "$Out\log-probe.txt" -Encoding UTF8
    Write-Host "Original Nahimic profile, volume and mute restored. Log: $Out\log-probe.txt"
    Write-Host "Go back to Fedora with Restart (not Shut down)."
}

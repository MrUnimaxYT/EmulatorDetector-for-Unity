using System;
using System.Collections.Generic;
using System.IO;
#if UNITY_ANDROID && !UNITY_EDITOR
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
#endif

public static class AndroidEmulatorDetector
{
    public const int DefaultThreshold = 50;

    public readonly struct DetectionResult
    {
        public readonly int Score;
        public readonly bool IsLikelyEmulator;
        public readonly bool IsChromeOs;
        public readonly bool IsPlayGamesPc;
        public readonly IReadOnlyList<string> Signals;

        public DetectionResult(int score, bool chromeOs, bool playGamesPc, string[] signals)
        {
            Score = score;
            IsChromeOs = chromeOs;
            IsPlayGamesPc = playGamesPc;
            Signals = Array.AsReadOnly(signals);
            IsLikelyEmulator = !chromeOs && !playGamesPc && score >= DefaultThreshold;
        }
    }

    private static DetectionResult? _cached;

    // Вызывать из главного потока Unity.
    public static DetectionResult Evaluate()
    {
        if (!_cached.HasValue) _cached = Run();
        return _cached.Value;
    }

    public static bool IsEmulator(int threshold = DefaultThreshold)
    {
        DetectionResult r = Evaluate();
        return !r.IsChromeOs && !r.IsPlayGamesPc && r.Score >= threshold;
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    [DllImport("c")]
    private static extern int __system_property_get(string name, byte[] value);

    private static DetectionResult Run()
    {
        int score = 0;
        var signals = new List<string>();
        bool chromeOs = false, playGamesPc = false;

        void Check(string tag, int weight, Func<bool> test)
        {
            try
            {
                if (!test()) return;
                score += weight;
                signals.Add(tag);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[EmulatorDetector] {tag}: {ex.Message}");
            }
        }

        // Сильные признаки: каждого достаточно
        Check("qemu_prop", 60, () => Prop("ro.kernel.qemu") == "1" || Prop("ro.boot.qemu") == "1");
        Check("virtual_hardware", 60, () => ContainsAny(Build("HARDWARE"), "goldfish", "ranchu", "vbox86"));
        Check("sdk_build", 50, () =>
            Build("PRODUCT").StartsWith("sdk") ||
            ContainsAny(Build("PRODUCT"), "vbox86p") ||
            ContainsAny(Build("MODEL"), "sdk built for", "android sdk", "emulator", "droid4x") ||
            ContainsAny(Build("MANUFACTURER"), "genymotion", "tiantianvm"));
        Check("emulator_files", 50, () => AnyExists(
            "/dev/qemu_pipe", "/dev/goldfish_pipe", "/dev/socket/qemud",
            "/dev/socket/genyd", "/dev/socket/baseband_genyd",
            "/system/bin/nox-prop", "/system/bin/noxd",
            "/fstab.vbox86", "/init.vbox86.rc"));

        // Средние признаки: нужна комбинация
        Check("x86_abi", 30, HasX86Abi);
        Check("native_bridge", 30, HasNativeBridge);

        // Слабые признаки
        Check("generic_build", 15, () =>
            Build("BRAND").StartsWith("generic") ||
            Build("DEVICE").StartsWith("generic") ||
            ContainsAny(Build("FINGERPRINT"), "generic", "vbox"));
        Check("cpu_hypervisor", 15, () => File.ReadAllText("/proc/cpuinfo").Contains("hypervisor"));
        Check("no_accelerometer", 15, HasNoAccelerometer);

        try
        {
            chromeOs = HasFeature("org.chromium.arc") ||
                       HasFeature("org.chromium.arc.device_management");
            playGamesPc = HasFeature("com.google.android.play.feature.HPE_EXPERIENCE");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[EmulatorDetector] features: {ex.Message}");
        }

        return new DetectionResult(score, chromeOs, playGamesPc, signals.ToArray());
    }

    private static string Prop(string name)
    {
        var buffer = new byte[92]; // PROP_VALUE_MAX
        int length = __system_property_get(name, buffer);
        return length > 0 ? Encoding.UTF8.GetString(buffer, 0, length) : string.Empty;
    }

    private static string Build(string field)
    {
        using var build = new AndroidJavaClass("android.os.Build");
        return (build.GetStatic<string>(field) ?? string.Empty).ToLowerInvariant();
    }

    private static bool ContainsAny(string value, params string[] needles)
    {
        foreach (string needle in needles)
            if (value.Contains(needle)) return true;
        return false;
    }

    private static bool AnyExists(params string[] paths)
    {
        foreach (string path in paths)
            if (File.Exists(path) || Directory.Exists(path)) return true;
        return false;
    }

    private static bool HasX86Abi()
    {
        return Prop("ro.product.cpu.abilist").Contains("x86");
    }

    private static bool HasNativeBridge()
    {
        string bridge = Prop("ro.dalvik.vm.native.bridge");
        if (bridge.Length > 0 && bridge != "0") return true;

        return AnyExists(
            "/system/lib/libhoudini.so", "/system/lib64/libhoudini.so",
            "/system/lib/libndk_translation.so", "/system/lib64/libndk_translation.so");
    }

    private static AndroidJavaObject Activity()
    {
        using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        return player.GetStatic<AndroidJavaObject>("currentActivity");
    }

    private static bool HasFeature(string feature)
    {
        using var activity = Activity();
        using var pm = activity.Call<AndroidJavaObject>("getPackageManager");
        return pm.Call<bool>("hasSystemFeature", feature);
    }

    private static bool HasNoAccelerometer()
    {
        using var activity = Activity();
        using var manager = activity.Call<AndroidJavaObject>("getSystemService", "sensor");
        if (manager == null) return false;

        using var sensor = manager.Call<AndroidJavaObject>("getDefaultSensor", 1); // TYPE_ACCELEROMETER
        return sensor == null;
    }
#else
    private static DetectionResult Run()
    {
        return new DetectionResult(0, false, false, Array.Empty<string>());
    }
#endif
}

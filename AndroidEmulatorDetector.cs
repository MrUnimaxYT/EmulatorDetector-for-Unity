using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public static class AndroidEmulatorDetector
{
    public readonly struct DetectionResult
    {
        public readonly int Score;
        public readonly bool IsLikelyEmulator;
        public readonly string[] Signals;

        public DetectionResult(int score, bool isLikelyEmulator, string[] signals)
        {
            Score = score;
            IsLikelyEmulator = isLikelyEmulator;
            Signals = signals;
        }
    }

    private const int EmulatorThreshold = 50;

    public static bool IsEmulator(int threshold = EmulatorThreshold)
    {
        return Evaluate().Score >= threshold;
    }

    public static DetectionResult Evaluate()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        int score = 0;
        var signals = new List<string>();

        AddSignal(signals, ref score, CheckBuildProps(), 35, "build_props");
        AddSignal(signals, ref score, CheckKernelAndCpu(), 30, "kernel_cpu");
        AddSignal(signals, ref score, CheckEmulatorFiles(), 25, "emulator_files");
        AddSignal(signals, ref score, CheckPackages(), 25, "emulator_packages");
        AddSignal(signals, ref score, CheckTelephonySignals(), 15, "telephony");

        return new DetectionResult(score, score >= EmulatorThreshold, signals.ToArray());
#else
        return new DetectionResult(0, false, Array.Empty<string>());
#endif
    }

    private static void AddSignal(List<string> signals, ref int score, bool matched, int weight, string tag)
    {
        if (!matched) return;
        score += weight;
        signals.Add(tag);
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private static bool CheckBuildProps()
    {
        try
        {
            using var build = new AndroidJavaClass("android.os.Build");

            string product = SafeLower(GetStaticString(build, "PRODUCT"));
            string manufacturer = SafeLower(GetStaticString(build, "MANUFACTURER"));
            string brand = SafeLower(GetStaticString(build, "BRAND"));
            string device = SafeLower(GetStaticString(build, "DEVICE"));
            string model = SafeLower(GetStaticString(build, "MODEL"));
            string hardware = SafeLower(GetStaticString(build, "HARDWARE"));
            string fingerprint = SafeLower(GetStaticString(build, "FINGERPRINT"));

            if (hardware.Contains("goldfish") || hardware.Contains("ranchu") || hardware.Contains("vbox86"))
                return true;

            if (model.Contains("sdk built for x86") || model.Contains("emulator") || model.Contains("droid4x"))
                return true;

            if (product.Contains("sdk_gphone") || product.Contains("vbox86p") || product.Contains("nox") || product.Contains("andy"))
                return true;

            if (manufacturer.Contains("genymotion") || manufacturer.Contains("tiantianvm") || manufacturer == "unknown")
                return true;

            if (brand.StartsWith("generic") || device.StartsWith("generic"))
                return true;

            if (fingerprint.Contains("generic") || fingerprint.Contains("vbox"))
                return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[EmulatorDetector] CheckBuildProps failed: {ex.Message}");
        }

        return false;
    }

    private static bool CheckKernelAndCpu()
    {
        try
        {
            string[] paths = { "/proc/cpuinfo", "/proc/version" };
            foreach (string path in paths)
            {
                if (!File.Exists(path)) continue;
                string content = SafeLower(File.ReadAllText(path));
                if (content.Contains("goldfish") || content.Contains("ranchu") || content.Contains("hypervisor"))
                    return true;
            }

            using var sysProps = new AndroidJavaClass("android.os.SystemProperties");
            string qemu = SafeLower(sysProps.CallStatic<string>("get", "ro.kernel.qemu", "0"));
            if (qemu == "1")
                return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[EmulatorDetector] CheckKernelAndCpu failed: {ex.Message}");
        }

        return false;
    }

    private static bool CheckEmulatorFiles()
    {
        string[] paths =
        {
            "/dev/socket/qemud",
            "/dev/qemu_pipe",
            "/dev/socket/genyd",
            "/dev/socket/baseband_genyd",
            "/system/bin/nox-prop",
            "/system/bin/noxd",
            "/system/lib/libnoxd.so",
            "/system/lib64/libnoxd.so",
            "/fstab.vbox86",
            "/init.vbox86.rc",
            "/ueventd.android_x86.rc"
        };

        foreach (string path in paths)
        {
            try
            {
                if (File.Exists(path) || Directory.Exists(path))
                    return true;
            }
            catch
            {
                // SELinux
            }
        }

        return false;
    }

    private static bool CheckPackages()
    {
        string[] packages =
        {
            "com.google.android.launcher.layouts.genymotion",
            "com.bluestacks",
            "com.bignox.app",
            "com.microvirt.installer"
        };

        try
        {
            using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            using var packageManager = activity.Call<AndroidJavaObject>("getPackageManager");

            foreach (string pkg in packages)
            {
                try
                {
                    using var intent = packageManager.Call<AndroidJavaObject>("getLaunchIntentForPackage", pkg);
                    if (intent == null) continue;

                    using var activities = packageManager.Call<AndroidJavaObject>("queryIntentActivities", intent, 0);
                    if (activities != null && activities.Call<int>("size") > 0)
                        return true;
                }
                catch
                {
                    //errors
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[EmulatorDetector] CheckPackages failed: {ex.Message}");
        }

        return false;
    }

    private static bool CheckTelephonySignals()
    {
        try
        {
            using var build = new AndroidJavaClass("android.os.Build");
            string radio = build.CallStatic<string>("getRadioVersion");

            using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            using var telephony = activity.Call<AndroidJavaObject>("getSystemService", "phone");
            if (telephony == null) return false;

            string operatorName = SafeLower(telephony.Call<string>("getNetworkOperatorName"));
            if (operatorName.Contains("android") || operatorName == "unknown")
                return true;

            if (string.IsNullOrWhiteSpace(radio) && string.IsNullOrEmpty(operatorName))
                return true;
        }
        catch
        {
            // tablet
        }

        return false;
    }

    private static string GetStaticString(AndroidJavaClass cls, string fieldName)
    {
        try
        {
            return cls.GetStatic<string>(fieldName) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string SafeLower(string value)
    {
        return string.IsNullOrEmpty(value) ? string.Empty : value.ToLowerInvariant();
    }
#endif
}

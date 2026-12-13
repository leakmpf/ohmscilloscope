using Android.Content;
using Android.Net;
using Android.Net.Wifi;
using ohmscilloscope.Helpers;

namespace ohmscilloscope.Services;

/// <summary>
/// Holds a WiFi lock while the sample stream is running, so Android does not put the
/// radio into power save between packets. Needs the WAKE_LOCK permission.
/// </summary>
internal static class WifiStreamLock
{
    private static readonly object SyncRoot = new();
    private static WifiManager.WifiLock? _wifiLock;

    public static void Acquire()
    {
        lock (SyncRoot)
        {
            try
            {
                _wifiLock ??= Create();
                if (_wifiLock is { IsHeld: false })
                    _wifiLock.Acquire();
            }
            catch (Exception exception)
            {
                // The stream also works without the lock, just less reliably.
                _ = ErrorLogger.LogErrorAsync("Failed to acquire the WiFi lock", exception);
            }
        }
    }

    public static void Release()
    {
        lock (SyncRoot)
        {
            try
            {
                if (_wifiLock is { IsHeld: true })
                    _wifiLock.Release();
            }
            catch (Exception exception)
            {
                _ = ErrorLogger.LogErrorAsync("Failed to release the WiFi lock", exception);
            }
        }
    }

    private static WifiManager.WifiLock? Create()
    {
        var manager = global::Android.App.Application.Context.GetSystemService(Context.WifiService) as WifiManager;

        // Low latency exists since Android 10 and replaces high perf there.
        var mode = OperatingSystem.IsAndroidVersionAtLeast(29)
            ? WifiMode.FullLowLatency
            : WifiMode.FullHighPerf;

        var wifiLock = manager?.CreateWifiLock(mode, "ohmscilloscope:stream");
        wifiLock?.SetReferenceCounted(false);
        return wifiLock;
    }
}

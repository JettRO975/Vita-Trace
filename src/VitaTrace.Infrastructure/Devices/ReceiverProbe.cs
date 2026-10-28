using VitaTrace.Core.Abstractions;
using VitaTrace.Core.Models;

namespace VitaTrace.Infrastructure.Devices;

/// <summary>
/// 2.4G 接收器原始帧探针。
///
/// 很多接收器的配对设备没有独立 HID 接口，只会把键盘/鼠标状态和厂商
/// 状态帧一起塞在接收器的厂商集合里。当前没有公开协议时，直接猜电量是
/// 不负责任的；这里只做“只读、不发送任何命令”的被动抓帧，把原始字节写进
/// 日志，方便根据真实设备补协议。
///
/// 约束：
/// - 只打开 Usage Page 为厂商页（0xFF00 以上或 0x00C0）的接口；
/// - 只读，不调用 SetOutput/SetFeature，避免改变设备状态；
/// - 每个接口最多抓两帧，超时就放弃；
/// - 不解析、不显示百分比，避免把普通状态字节误当电量。
/// </summary>
public sealed class ReceiverProbe
{
    private const int ReadTimeoutMs = 1200;
    private const int MaxFramesPerInterface = 2;

    private readonly IAppLogger _logger;

    public ReceiverProbe(IAppLogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>在后台线程调用；会阻塞最多约数秒，不能放在 UI 线程。</summary>
    public void Capture(IEnumerable<PeripheralDevice> devices)
    {
        foreach (var device in devices)
        {
            if (device.Kind != DeviceKind.Receiver)
            {
                continue;
            }

            _logger.Info(
                $"接收器诊断开始：{device.EffectiveName} | VID_{device.VendorId:X4} PID_{device.ProductId:X4} | " +
                $"interfaces={device.InterfacePaths.Count}");

            foreach (var path in device.InterfacePaths)
            {
                TryCaptureInterface(device, path);
            }

            _logger.Info($"接收器诊断结束：{device.EffectiveName}");
        }
    }

    private void TryCaptureInterface(PeripheralDevice device, string path)
    {
        // 键盘/鼠标/消费者集合在 Windows 上通常只允许系统读取，强行打开
        // 会得到 Win32=5，只会在日志里制造噪音；厂商集合通常是 col04/col05
        // 或 mi_00 的 FFxx 接口。
        if (path.Contains("\\kbd", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("&col01", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("&col02", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("&col03", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            using var handle = HidRequestResponse.OpenReadOnly(path);
            if (handle.IsInvalid)
            {
                _logger.Info($"接收器诊断：打开失败 {path}（{HidRequestResponse.LastErrorText()}）");
                return;
            }

            if (!HidNativeMethods.TryGetCaps(handle, out var caps))
            {
                _logger.Info($"接收器诊断：读取 Caps 失败 {path}");
                return;
            }

            if (!IsVendorUsage(caps.UsagePage) || caps.InputReportByteLength <= 0)
            {
                return;
            }

            _logger.Info(
                $"接收器诊断：{device.EffectiveName} | usage=0x{caps.UsagePage:X4}/0x{caps.Usage:X4} | " +
                $"in={caps.InputReportByteLength} out={caps.OutputReportByteLength} | {path}");

            for (var i = 0; i < MaxFramesPerInterface; i++)
            {
                var frame = HidRequestResponse.TryRead(handle, caps.InputReportByteLength, ReadTimeoutMs);
                if (frame is null || frame.Length == 0)
                {
                    break;
                }

                _logger.Info($"接收器诊断：{device.EffectiveName} 被动帧 {i + 1}：{Convert.ToHexString(frame)}");

                // FFBC/0088 在部分 YICHIP 接收器上是 2 字节厂商状态帧。
                // 只记录“疑似百分比”，不直接显示到界面，等真机对照后再定协议。
                if (caps.UsagePage == 0xFFBC && caps.Usage == 0x0088 &&
                    frame.Length >= 2 && frame[^1] <= 100)
                {
                    _logger.Info(
                        $"接收器诊断：{device.EffectiveName} FFBC/0088 末字节疑似百分比={frame[^1]}（未验证，不展示）");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warn($"接收器诊断失败：{path}", ex);
        }
    }

    /// <summary>厂商自定义 Usage Page；0x00C0 是 Chen HG 这类接收器使用的页。</summary>
    private static bool IsVendorUsage(ushort usagePage)
        => usagePage >= 0xFF00 || usagePage == 0x00C0;
}

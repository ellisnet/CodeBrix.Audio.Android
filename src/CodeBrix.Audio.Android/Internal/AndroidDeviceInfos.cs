using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CodeBrix.Audio.Engine.Enums;
using CodeBrix.Audio.Engine.Structs;

namespace CodeBrix.Audio.Android.Internal;

// One AudioDeviceInfo, as plain values: its getId(), getType() (an AudioDeviceInfo.TYPE_* constant),
// getProductName() and getAddress().
internal readonly record struct AndroidAudioDeviceEntry(int Id, int Type, string ProductName, string Address);

// One attached USB device, as plain values from UsbManager.getDeviceList(). IsAudio is true when one of its
// interfaces has the USB audio class. SerialNumber is empty when the application has no permission to read it.
internal readonly record struct AndroidUsbDeviceEntry(
    ushort VendorId, ushort ProductId, string ProductName, string SerialNumber, bool IsAudio);

// Builds the DeviceInfo values AndroidAudioEngine reports for its playback and capture lists.
// Kept free of Android types so the host tests can compile it in: the engine passes plain values read from
// AudioDeviceInfo and UsbDevice, never the Android objects themselves.
internal static class AndroidDeviceInfos
{
    // The OsDeviceIdBackend name for ids taken from Android's AudioDeviceInfo.getId(). That id is
    // the one AudioManager, AudioRecord / AudioTrack routing and AAudio / Oboe all use for a device.
    internal const string OsDeviceIdBackend = "android";

    // AudioDeviceInfo.TYPE_* values used below (android.media.AudioDeviceInfo).
    internal const int TypeBuiltinEarpiece = 1, TypeBuiltinSpeaker = 2, TypeWiredHeadset = 3,
        TypeWiredHeadphones = 4, TypeLineAnalog = 5, TypeLineDigital = 6, TypeBluetoothSco = 7,
        TypeBluetoothA2dp = 8, TypeHdmi = 9, TypeHdmiArc = 10, TypeUsbDevice = 11, TypeUsbAccessory = 12,
        TypeDock = 13, TypeFm = 14, TypeBuiltinMic = 15, TypeFmTuner = 16, TypeTvTuner = 17,
        TypeTelephony = 18, TypeAuxLine = 19, TypeIp = 20, TypeBus = 21, TypeUsbHeadset = 22,
        TypeHearingAid = 23, TypeBuiltinSpeakerSafe = 24, TypeRemoteSubmix = 25, TypeBleHeadset = 26,
        TypeBleSpeaker = 27, TypeEchoReference = 28, TypeHdmiEarc = 29, TypeBleBroadcast = 30,
        TypeDockAnalog = 31, TypeMultichannelGroup = 32;

    // The synthetic first entry: Id 0 lets Android pick the route. It names no OS device, so it
    // carries no OsDeviceId (an application that wants the routed device's id reads
    // AndroidAudioDiagnostics.DeviceId from the open stream).
    internal static DeviceInfo SystemDefault() =>
        new() { Id = 0, Name = "System default", IsDefault = true, SupportedDataFormats = [] };

    // Whether an ordinary application can open a stream on a device of this type. Android lists some
    // devices that only system components may use, and opening one fails (Oboe / AAudio error -896, with
    // "permission denied" from the audio policy in logcat):
    //   TYPE_TELEPHONY (both directions) and TYPE_REMOTE_SUBMIX (capture) - seen failing on a Galaxy Tab S8
    //     (Android 16) and an Android 13 x86_64 device;
    //   TYPE_ECHO_REFERENCE, TYPE_FM_TUNER and TYPE_TV_TUNER - capture sources Android reserves for
    //     privileged (system) applications.
    internal static bool IsApplicationUsable(int type) => type switch
    {
        TypeTelephony or TypeRemoteSubmix or TypeEchoReference or TypeFmTuner or TypeTvTuner => false,
        _ => true
    };

    // The words a device of this type is named with in the lists.
    internal static string TypeName(int type) => type switch
    {
        TypeBuiltinEarpiece => "Built-in earpiece",
        TypeBuiltinSpeaker => "Built-in speaker",
        TypeBuiltinSpeakerSafe => "Built-in speaker (safe)",
        TypeBuiltinMic => "Built-in microphone",
        TypeWiredHeadset => "Wired headset",
        TypeWiredHeadphones => "Wired headphones",
        TypeLineAnalog => "Analog line",
        TypeLineDigital => "Digital line",
        TypeAuxLine => "Aux line",
        TypeBluetoothSco => "Bluetooth headset (call audio)",
        TypeBluetoothA2dp => "Bluetooth",
        TypeBleHeadset => "Bluetooth LE headset",
        TypeBleSpeaker => "Bluetooth LE speaker",
        TypeBleBroadcast => "Bluetooth LE broadcast",
        TypeHearingAid => "Hearing aid",
        TypeHdmi => "HDMI",
        TypeHdmiArc => "HDMI ARC",
        TypeHdmiEarc => "HDMI eARC",
        TypeUsbDevice => "USB audio",
        TypeUsbHeadset => "USB headset",
        TypeUsbAccessory => "USB accessory",
        TypeDock => "Dock",
        TypeDockAnalog => "Dock (analog)",
        TypeFm => "FM transmitter",
        TypeIp => "Network audio",
        TypeBus => "Audio bus",
        TypeMultichannelGroup => "Multichannel group",
        _ => "Audio device (type " + type.ToString(CultureInfo.InvariantCulture) + ")"
    };

    // How a device of this type is attached. Built-in and wired devices hang off the device's own audio
    // hardware, which Core calls Other; types that are not one piece of hardware (network, bus, groups,
    // unknown types) stay Unknown.
    internal static DeviceTransport TransportOf(int type) => type switch
    {
        TypeUsbDevice or TypeUsbHeadset or TypeUsbAccessory => DeviceTransport.Usb,
        TypeBluetoothSco or TypeBluetoothA2dp or TypeBleHeadset or TypeBleSpeaker or TypeBleBroadcast
            or TypeHearingAid => DeviceTransport.Bluetooth,
        TypeBuiltinEarpiece or TypeBuiltinSpeaker or TypeBuiltinSpeakerSafe or TypeBuiltinMic
            or TypeWiredHeadset or TypeWiredHeadphones or TypeLineAnalog or TypeLineDigital or TypeAuxLine
            or TypeHdmi or TypeHdmiArc or TypeHdmiEarc or TypeDock or TypeDockAnalog or TypeFm
            => DeviceTransport.Other,
        _ => DeviceTransport.Unknown
    };

    // Whether the product name says anything: for built-in devices Android reports the phone or tablet's
    // own model name, which would only repeat itself in every entry.
    private static bool IsBuiltIn(int type) =>
        type is TypeBuiltinEarpiece or TypeBuiltinSpeaker or TypeBuiltinSpeakerSafe or TypeBuiltinMic;

    // The hardware entries of one list (outputs or inputs), in Android's order: devices an application
    // cannot open are left out, each entry is named after its type (plus the product name for external
    // devices), entries that would share a name are told apart by their address or a number, USB
    // entries carry the USB identity of the matching attached USB device when that can be told, and
    // Bluetooth entries carry their Bluetooth address when Android shows it in full.
    internal static DeviceInfo[] ForDevices(IEnumerable<AndroidAudioDeviceEntry> devices,
        IReadOnlyList<AndroidUsbDeviceEntry> usbDevices)
    {
        var usable = devices.Where(d => IsApplicationUsable(d.Type)).ToArray();
        var names = usable.Select(BaseName).ToArray();
        for (int i = 0; i < names.Length; ++i)
        {
            string name = names[i];
            int[] same = Enumerable.Range(0, names.Length).Where(j => names[j] == name).ToArray();
            if (same.Length < 2) continue;
            bool addressesTellApart = same.All(j => !string.IsNullOrWhiteSpace(usable[j].Address))
                && same.Select(j => usable[j].Address).Distinct(StringComparer.Ordinal).Count() == same.Length;
            for (int k = 0; k < same.Length; ++k)
                names[same[k]] = addressesTellApart
                    ? $"{name} ({usable[same[k]].Address})"
                    : $"{name} {(k + 1).ToString(CultureInfo.InvariantCulture)}";
        }
        var result = new DeviceInfo[usable.Length];
        for (int i = 0; i < usable.Length; ++i)
        {
            var device = usable[i];
            var transport = TransportOf(device.Type);
            var usb = transport == DeviceTransport.Usb ? MatchUsb(device.ProductName, usbDevices) : null;
            string bluetoothAddress = transport == DeviceTransport.Bluetooth ? device.Address : string.Empty;
            result[i] = ForDevice(device.Id, names[i], transport, usb, bluetoothAddress);
        }
        return result;
    }

    private static string BaseName(AndroidAudioDeviceEntry device)
    {
        string type = TypeName(device.Type);
        string product = device.ProductName?.Trim();
        return IsBuiltIn(device.Type) || string.IsNullOrEmpty(product) ? type : $"{type}: {product}";
    }

    // Android's AudioDeviceInfo carries no USB ids, so they come from the attached USB devices. The audio
    // device's product name is the sound card's name, which contains the USB product name (for example
    // "USB-Audio - C922 Pro Stream Webcam" for the USB product "C922 Pro Stream Webcam"). A USB audio device
    // whose product name appears there is the match when it is the only one; otherwise, the only attached
    // USB audio device is. Anything less certain leaves the identity unknown.
    internal static AndroidUsbDeviceEntry? MatchUsb(string audioProductName,
        IReadOnlyList<AndroidUsbDeviceEntry> usbDevices)
    {
        var audio = usbDevices.Where(u => u.IsAudio).ToArray();
        if (!string.IsNullOrWhiteSpace(audioProductName))
        {
            var named = audio.Where(u => !string.IsNullOrWhiteSpace(u.ProductName)
                && audioProductName.Contains(u.ProductName.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
            if (named.Length == 1) return named[0];
            if (named.Length > 1) return null;
        }
        return audio.Length == 1 ? audio[0] : null;
    }

    // One hardware entry. SupportedDataFormats stays empty on purpose (see MAINTAINER-README.txt).
    // HardwarePath stays empty: Android gives an application no stable device-tree location for audio
    // hardware. bluetoothAddress is AudioDeviceInfo.getAddress() of a Bluetooth device as Android reports it;
    // Core's DeviceInfo.BluetoothAddress normalises it and stores nothing for the masked address Android
    // gives an application without the BLUETOOTH_CONNECT permission ("XX:XX:XX:XX:CF:26").
    internal static DeviceInfo ForDevice(int androidDeviceId, string name,
        DeviceTransport transport = DeviceTransport.Unknown, AndroidUsbDeviceEntry? usb = null,
        string bluetoothAddress = "") => new()
    {
        Id = androidDeviceId,
        Name = name,
        IsDefault = false,
        SupportedDataFormats = [],
        OsDeviceId = androidDeviceId.ToString(CultureInfo.InvariantCulture),
        OsDeviceIdBackend = OsDeviceIdBackend,
        Transport = transport,
        UsbVendorId = usb?.VendorId,
        UsbProductId = usb?.ProductId,
        UsbSerialNumber = usb?.SerialNumber ?? string.Empty,
        BluetoothAddress = bluetoothAddress
    };
}

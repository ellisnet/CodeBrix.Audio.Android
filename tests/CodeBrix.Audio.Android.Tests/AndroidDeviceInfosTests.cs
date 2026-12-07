using System;
using System.Globalization;
using System.Linq;
using CodeBrix.Audio.Android.Internal;
using CodeBrix.Audio.Engine.Enums;
using CodeBrix.Audio.Engine.Structs;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Audio.Android.Tests;

// AndroidDeviceInfos is compiled into this project as a linked source file (see the csproj): it
// builds every DeviceInfo AndroidAudioEngine puts in PlaybackDevices and CaptureDevices, from the
// AudioDeviceInfo and UsbDevice values the engine reads on the device.
public sealed class AndroidDeviceInfosTests
{
    [Fact]
    public void OsDeviceIdBackend_is_android()
        => AndroidDeviceInfos.OsDeviceIdBackend.Should().Be("android");

    [Fact]
    public void SystemDefault_is_id_zero_and_names_no_os_device()
    {
        //Arrange

        //Act
        var info = AndroidDeviceInfos.SystemDefault();

        //Assert
        info.Id.Should().Be((nint)0);
        info.Name.Should().Be("System default");
        info.IsDefault.Should().BeTrue();
        info.SupportedDataFormats.Should().BeEmpty();
        info.OsDeviceId.Should().BeNull();
        info.OsDeviceIdBackend.Should().BeNull();
    }

    [Theory]
    [InlineData(1, "1")]
    [InlineData(27, "27")]
    [InlineData(4096, "4096")]
    [InlineData(int.MaxValue, "2147483647")]
    public void ForDevice_reports_the_android_device_id_as_the_os_device_id(int androidId, string expected)
    {
        //Arrange

        //Act
        var info = AndroidDeviceInfos.ForDevice(androidId, "USB-Audio - C922 Pro Stream Webcam");

        //Assert
        info.OsDeviceId.Should().Be(expected);
        info.OsDeviceIdBackend.Should().Be("android");
    }

    [Fact]
    public void ForDevice_keeps_the_engine_id_name_and_empty_formats()
    {
        //Arrange

        //Act
        var info = AndroidDeviceInfos.ForDevice(27, "Galaxy Tab S8");

        //Assert
        info.Id.Should().Be((nint)27);
        info.Name.Should().Be("Galaxy Tab S8");
        info.IsDefault.Should().BeFalse();
        info.SupportedDataFormats.Should().BeEmpty();
    }

    [Fact]
    public void ForDevice_formats_the_id_with_the_invariant_culture()
    {
        //Arrange - a culture whose negative sign is not "-"
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "~";
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        string osDeviceId;

        //Act
        try { osDeviceId = AndroidDeviceInfos.ForDevice(-5, "odd").OsDeviceId; }
        finally { CultureInfo.CurrentCulture = previous; }

        //Assert
        osDeviceId.Should().Be("-5");
    }

    [Fact]
    public void ForDevice_ids_are_stable_across_enumerations()
    {
        //Arrange
        var first = AndroidDeviceInfos.ForDevice(12, "Built-in microphone");

        //Act
        var second = AndroidDeviceInfos.ForDevice(12, "Built-in microphone");

        //Assert
        second.Id.Should().Be(first.Id);
        second.OsDeviceId.Should().Be(first.OsDeviceId);
        second.OsDeviceIdBackend.Should().Be(first.OsDeviceIdBackend);
    }
    // The output list a Galaxy Tab S8 reports: the speaker and the telephony uplink, both with the
    // tablet's model as product name.
    private static readonly AndroidAudioDeviceEntry[] TabletOutputs =
    [
        new(2, AndroidDeviceInfos.TypeBuiltinSpeaker, "SM-X700", ""),
        new(12, AndroidDeviceInfos.TypeTelephony, "SM-X700", "")
    ];

    // Its input list: three built-in microphones told apart by address, the telephony downlink and the
    // remote submix.
    private static readonly AndroidAudioDeviceEntry[] TabletInputs =
    [
        new(19, AndroidDeviceInfos.TypeBuiltinMic, "SM-X700", "bottom"),
        new(20, AndroidDeviceInfos.TypeTelephony, "SM-X700", ""),
        new(21, AndroidDeviceInfos.TypeBuiltinMic, "SM-X700", "back"),
        new(22, AndroidDeviceInfos.TypeBuiltinMic, "SM-X700", "both"),
        new(25, AndroidDeviceInfos.TypeRemoteSubmix, "SM-X700", "0")
    ];

    private static readonly AndroidUsbDeviceEntry C922 = new(0x046d, 0x085c, "C922 Pro Stream Webcam", "A1B2C3", true);
    private static readonly AndroidUsbDeviceEntry Keyboard = new(0x046d, 0xc31c, "USB Keyboard", "", false);
    private static readonly AndroidUsbDeviceEntry Headset = new(0x1395, 0x0300, "EPOS PC 8 USB", "", true);

    [Fact]
    public void ForDevices_leaves_out_the_outputs_an_application_cannot_open()
    {
        //Arrange

        //Act
        var infos = AndroidDeviceInfos.ForDevices(TabletOutputs, []);

        //Assert
        infos.Select(i => (int)i.Id).Should().Equal(2);
    }

    [Fact]
    public void ForDevices_leaves_out_the_inputs_an_application_cannot_open()
    {
        //Arrange

        //Act
        var infos = AndroidDeviceInfos.ForDevices(TabletInputs, []);

        //Assert
        infos.Select(i => (int)i.Id).Should().Equal(19, 21, 22);
    }

    [Theory]
    [InlineData(AndroidDeviceInfos.TypeTelephony)]
    [InlineData(AndroidDeviceInfos.TypeRemoteSubmix)]
    [InlineData(AndroidDeviceInfos.TypeEchoReference)]
    [InlineData(AndroidDeviceInfos.TypeFmTuner)]
    [InlineData(AndroidDeviceInfos.TypeTvTuner)]
    public void Devices_reserved_for_system_components_are_not_usable(int type)
        => AndroidDeviceInfos.IsApplicationUsable(type).Should().BeFalse();

    [Theory]
    [InlineData(AndroidDeviceInfos.TypeBuiltinSpeaker)]
    [InlineData(AndroidDeviceInfos.TypeBuiltinMic)]
    [InlineData(AndroidDeviceInfos.TypeWiredHeadset)]
    [InlineData(AndroidDeviceInfos.TypeBluetoothA2dp)]
    [InlineData(AndroidDeviceInfos.TypeUsbHeadset)]
    [InlineData(99)]
    public void Ordinary_and_unknown_device_types_are_usable(int type)
        => AndroidDeviceInfos.IsApplicationUsable(type).Should().BeTrue();

    [Fact]
    public void Built_in_devices_are_named_by_type_without_the_model_name()
    {
        //Arrange

        //Act
        var infos = AndroidDeviceInfos.ForDevices(TabletOutputs, []);

        //Assert
        infos[0].Name.Should().Be("Built-in speaker");
    }

    [Fact]
    public void Entries_sharing_a_name_are_told_apart_by_address()
    {
        //Arrange

        //Act
        var infos = AndroidDeviceInfos.ForDevices(TabletInputs, []);

        //Assert
        infos.Select(i => i.Name).Should().Equal(
            "Built-in microphone (bottom)", "Built-in microphone (back)", "Built-in microphone (both)");
    }

    [Fact]
    public void Entries_sharing_a_name_without_distinct_addresses_are_numbered()
    {
        //Arrange
        AndroidAudioDeviceEntry[] devices =
        [
            new(3, AndroidDeviceInfos.TypeBuiltinMic, "Pixel", ""),
            new(4, AndroidDeviceInfos.TypeBuiltinMic, "Pixel", "")
        ];

        //Act
        var infos = AndroidDeviceInfos.ForDevices(devices, []);

        //Assert
        infos.Select(i => i.Name).Should().Equal("Built-in microphone 1", "Built-in microphone 2");
    }

    [Fact]
    public void External_devices_are_named_by_type_and_product()
    {
        //Arrange
        AndroidAudioDeviceEntry[] devices =
        [
            new(7, AndroidDeviceInfos.TypeBluetoothA2dp, "WH-1000XM5", "AA:BB:CC:DD:EE:FF"),
            new(9, AndroidDeviceInfos.TypeUsbDevice, "USB-Audio - C922 Pro Stream Webcam", "card=1;device=0"),
            new(10, AndroidDeviceInfos.TypeWiredHeadphones, "", "")
        ];

        //Act
        var infos = AndroidDeviceInfos.ForDevices(devices, []);

        //Assert
        infos.Select(i => i.Name).Should().Equal(
            "Bluetooth: WH-1000XM5", "USB audio: USB-Audio - C922 Pro Stream Webcam", "Wired headphones");
    }

    [Fact]
    public void An_unknown_device_type_is_named_with_its_number()
        => AndroidDeviceInfos.TypeName(99).Should().Be("Audio device (type 99)");

    [Theory]
    [InlineData(AndroidDeviceInfos.TypeUsbDevice, DeviceTransport.Usb)]
    [InlineData(AndroidDeviceInfos.TypeUsbHeadset, DeviceTransport.Usb)]
    [InlineData(AndroidDeviceInfos.TypeUsbAccessory, DeviceTransport.Usb)]
    [InlineData(AndroidDeviceInfos.TypeBluetoothA2dp, DeviceTransport.Bluetooth)]
    [InlineData(AndroidDeviceInfos.TypeBluetoothSco, DeviceTransport.Bluetooth)]
    [InlineData(AndroidDeviceInfos.TypeBleHeadset, DeviceTransport.Bluetooth)]
    [InlineData(AndroidDeviceInfos.TypeHearingAid, DeviceTransport.Bluetooth)]
    [InlineData(AndroidDeviceInfos.TypeBuiltinSpeaker, DeviceTransport.Other)]
    [InlineData(AndroidDeviceInfos.TypeBuiltinMic, DeviceTransport.Other)]
    [InlineData(AndroidDeviceInfos.TypeWiredHeadset, DeviceTransport.Other)]
    [InlineData(AndroidDeviceInfos.TypeHdmi, DeviceTransport.Other)]
    [InlineData(AndroidDeviceInfos.TypeIp, DeviceTransport.Unknown)]
    [InlineData(AndroidDeviceInfos.TypeBus, DeviceTransport.Unknown)]
    [InlineData(99, DeviceTransport.Unknown)]
    public void Transport_follows_the_device_type(int type, DeviceTransport expected)
        => AndroidDeviceInfos.TransportOf(type).Should().Be(expected);

    [Fact]
    public void A_usb_entry_carries_the_identity_of_the_usb_device_its_name_contains()
    {
        //Arrange
        AndroidAudioDeviceEntry[] devices =
            [new(9, AndroidDeviceInfos.TypeUsbDevice, "USB-Audio - C922 Pro Stream Webcam", "card=1;device=0")];

        //Act
        var info = AndroidDeviceInfos.ForDevices(devices, [Keyboard, Headset, C922]).Single();

        //Assert
        info.Transport.Should().Be(DeviceTransport.Usb);
        info.UsbVendorId.Should().Be((ushort)0x046d);
        info.UsbProductId.Should().Be((ushort)0x085c);
        info.UsbSerialNumber.Should().Be("A1B2C3");
        info.IsUsbDevice(0x046d, 0x085c).Should().BeTrue();
        info.HardwarePath.Should().BeEmpty();
    }

    [Fact]
    public void The_only_attached_usb_audio_device_matches_when_the_name_does_not()
    {
        //Arrange
        AndroidAudioDeviceEntry[] devices = [new(9, AndroidDeviceInfos.TypeUsbHeadset, "USB-Audio - Generic", "")];

        //Act
        var info = AndroidDeviceInfos.ForDevices(devices, [Keyboard, Headset]).Single();

        //Assert
        info.UsbVendorId.Should().Be((ushort)0x1395);
        info.UsbProductId.Should().Be((ushort)0x0300);
        info.UsbSerialNumber.Should().BeEmpty();
    }

    [Fact]
    public void Usb_identity_stays_unknown_when_the_match_is_ambiguous()
    {
        //Arrange
        AndroidAudioDeviceEntry[] devices = [new(9, AndroidDeviceInfos.TypeUsbHeadset, "USB-Audio - Generic", "")];

        //Act
        var info = AndroidDeviceInfos.ForDevices(devices, [Headset, C922]).Single();

        //Assert
        info.Transport.Should().Be(DeviceTransport.Usb);
        info.UsbVendorId.Should().BeNull();
        info.UsbProductId.Should().BeNull();
        info.UsbSerialNumber.Should().BeEmpty();
    }

    [Fact]
    public void Usb_identity_stays_unknown_when_two_usb_devices_share_the_product_name()
    {
        //Arrange
        var second = C922 with { SerialNumber = "Z9" };

        //Act
        var match = AndroidDeviceInfos.MatchUsb("USB-Audio - C922 Pro Stream Webcam", [C922, second]);

        //Assert
        match.Should().BeNull();
    }

    [Fact]
    public void Non_usb_entries_carry_no_usb_identity_even_with_a_usb_device_attached()
    {
        //Arrange

        //Act
        var info = AndroidDeviceInfos.ForDevices(TabletOutputs, [C922]).Single();

        //Assert
        info.Transport.Should().Be(DeviceTransport.Other);
        info.UsbVendorId.Should().BeNull();
        info.UsbProductId.Should().BeNull();
    }

    [Fact]
    public void ForDevices_keeps_the_os_device_ids()
    {
        //Arrange

        //Act
        var infos = AndroidDeviceInfos.ForDevices(TabletInputs, []);

        //Assert
        infos.Select(i => i.OsDeviceId).Should().Equal("19", "21", "22");
        infos.Should().OnlyContain(i => i.OsDeviceIdBackend == "android" && !i.IsDefault);
    }
    [Fact]
    public void A_bluetooth_entry_carries_its_full_address()
    {
        //Arrange
        AndroidAudioDeviceEntry[] devices =
        [
            new(212, AndroidDeviceInfos.TypeBluetoothA2dp, "Bose Wireless Cans", "c8:7b:23:09:cf:26"),
            new(215, AndroidDeviceInfos.TypeBluetoothSco, "Bose Wireless Cans", "C8:7B:23:09:CF:26")
        ];

        //Act
        var infos = AndroidDeviceInfos.ForDevices(devices, []);

        //Assert
        infos.Select(i => i.BluetoothAddress).Should().Equal("C8:7B:23:09:CF:26", "C8:7B:23:09:CF:26");
        infos.Should().OnlyContain(i => i.Transport == DeviceTransport.Bluetooth && i.IsBluetoothDevice("C8-7B-23-09-CF-26"));
    }

    [Fact]
    public void A_bluetooth_entry_has_no_address_when_android_masks_it()
    {
        //Arrange - what an application without BLUETOOTH_CONNECT is given
        AndroidAudioDeviceEntry[] devices =
            [new(212, AndroidDeviceInfos.TypeBluetoothA2dp, "Bose Wireless Cans", "XX:XX:XX:XX:CF:26")];

        //Act
        var info = AndroidDeviceInfos.ForDevices(devices, []).Single();

        //Assert
        info.Transport.Should().Be(DeviceTransport.Bluetooth);
        info.BluetoothAddress.Should().BeEmpty();
    }

    [Fact]
    public void The_bluetooth_devices_of_a_list_are_found_by_address()
    {
        //Arrange
        AndroidAudioDeviceEntry[] devices =
        [
            new(2, AndroidDeviceInfos.TypeBuiltinSpeaker, "SM-X700", ""),
            new(212, AndroidDeviceInfos.TypeBluetoothA2dp, "Bose Wireless Cans", "C8:7B:23:09:CF:26")
        ];
        var infos = AndroidDeviceInfos.ForDevices(devices, []);

        //Act
        var found = infos.FindByBluetoothAddress("c8:7b:23:09:cf:26");

        //Assert
        found.Should().NotBeNull();
        found.Value.Id.Should().Be((nint)212);
    }

    [Theory]
    [InlineData(AndroidDeviceInfos.TypeBuiltinMic)]
    [InlineData(AndroidDeviceInfos.TypeUsbDevice)]
    [InlineData(AndroidDeviceInfos.TypeWiredHeadset)]
    public void Only_bluetooth_entries_carry_an_address(int type)
    {
        //Arrange - an address-shaped value on a device that is not Bluetooth
        AndroidAudioDeviceEntry[] devices = [new(7, type, "Device", "C8:7B:23:09:CF:26")];

        //Act
        var info = AndroidDeviceInfos.ForDevices(devices, []).Single();

        //Assert
        info.BluetoothAddress.Should().BeEmpty();
    }
}

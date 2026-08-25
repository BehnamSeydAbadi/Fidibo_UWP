using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Device
{
    [DataContract]
    public sealed class RegisteredDevice
    {
        [DataMember(Name = "device_uuid")]
        public string DeviceUuid { get; set; }

        [DataMember(Name = "serial")]
        public string Serial { get; set; }

        [DataMember(Name = "vendor")]
        public string Vendor { get; set; }

        [DataMember(Name = "model")]
        public string Model { get; set; }
    }
}

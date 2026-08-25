using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Device
{
    [DataContract]
    public sealed class RegisterDeviceRequest
    {
        [DataMember(Name = "serial")]
        public string Serial { get; set; }

        [DataMember(Name = "vendor")]
        public string Vendor { get; set; }

        [DataMember(Name = "os")]
        public string OperatingSystem { get; set; }

        [DataMember(Name = "os_version")]
        public string OsVersion { get; set; }

        [DataMember(Name = "model")]
        public string Model { get; set; }

        [DataMember(Name = "app_version")]
        public string AppVersion { get; set; }

        [DataMember(Name = "installation_source")]
        public string InstallationSource { get; set; }

        public static RegisterDeviceRequest CreateForUwp(string serial, string appVersion)
        {
            return new RegisterDeviceRequest
            {
                Serial = serial,
                Vendor = "uwp",
                OperatingSystem = "windows",
                OsVersion = "uwp",
                Model = "windows-uwp",
                AppVersion = appVersion,
                InstallationSource = "uwp"
            };
        }
    }
}

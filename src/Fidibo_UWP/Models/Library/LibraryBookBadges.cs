using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Library
{
    [DataContract]
    public sealed class LibraryBookBadges
    {
        [DataMember(Name = "favorite")]
        public int Favorite { get; set; }

        [DataMember(Name = "read")]
        public int Read { get; set; }
    }
}

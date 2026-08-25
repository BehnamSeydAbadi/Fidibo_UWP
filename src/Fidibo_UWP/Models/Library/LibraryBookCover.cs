using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Library
{
    [DataContract]
    public sealed class LibraryBookCover
    {
        [DataMember(Name = "image")]
        public string Image { get; set; }
    }
}

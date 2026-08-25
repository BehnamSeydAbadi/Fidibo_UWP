using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Library
{
    /// <summary>
    /// Inner result row: data.result[0] contains the items array.
    /// </summary>
    [DataContract]
    public sealed class LibraryResultBucket
    {
        [DataMember(Name = "items")]
        public List<LibraryBook> Items { get; set; }
    }
}

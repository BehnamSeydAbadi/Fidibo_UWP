using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Common
{
    /// <summary>
    /// Standard Fidibo API wrapper: { "data": { "result": [ ... ] } }.
    /// </summary>
    [DataContract]
    public sealed class ApiEnvelope<T>
    {
        [DataMember(Name = "data")]
        public ApiData<T> Data { get; set; }
    }

    [DataContract]
    public sealed class ApiData<T>
    {
        [DataMember(Name = "result")]
        public List<T> Result { get; set; }

        [DataMember(Name = "per_page")]
        public int? PerPage { get; set; }

        [DataMember(Name = "total")]
        public int? Total { get; set; }

        public T GetFirstResult()
        {
            if (Result == null || Result.Count == 0)
            {
                return default(T);
            }

            return Result[0];
        }
    }
}

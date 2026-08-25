using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Common
{
    /// <summary>
    /// Typical error payload returned by Fidibo identity endpoints.
    /// </summary>
    [DataContract]
    public sealed class ApiErrorPayload
    {
        [DataMember(Name = "message")]
        public string Message { get; set; }

        [DataMember(Name = "msg")]
        public string Msg { get; set; }

        [DataMember(Name = "error")]
        public string Error { get; set; }

        [DataMember(Name = "code")]
        public string Code { get; set; }

        public string GetDisplayMessage()
        {
            if (!string.IsNullOrWhiteSpace(Message))
            {
                return Message;
            }

            if (!string.IsNullOrWhiteSpace(Msg))
            {
                return Msg;
            }

            if (!string.IsNullOrWhiteSpace(Error))
            {
                return Error;
            }

            return null;
        }
    }
}

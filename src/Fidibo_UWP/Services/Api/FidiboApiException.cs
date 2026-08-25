using System;
using System.Net;

namespace Fidibo_UWP.Services.Api
{
    public sealed class FidiboApiException : Exception
    {
        public FidiboApiException(string message)
            : base(message)
        {
        }

        public FidiboApiException(string message, Exception innerException)
            : base(message, innerException)
        {
        }

        public FidiboApiException(
            string message,
            HttpStatusCode statusCode,
            string responseBody)
            : base(message)
        {
            StatusCode = statusCode;
            ResponseBody = responseBody;
        }

        public HttpStatusCode? StatusCode { get; private set; }

        public string ResponseBody { get; private set; }

        public bool IsUnauthorized
        {
            get { return StatusCode == HttpStatusCode.Unauthorized; }
        }
    }
}

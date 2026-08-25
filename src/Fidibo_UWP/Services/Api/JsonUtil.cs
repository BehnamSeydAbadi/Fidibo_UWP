using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Fidibo_UWP.Services.Api
{
    /// <summary>
    /// Small JSON helper so the API client stays readable without third-party packages.
    /// </summary>
    internal static class JsonUtil
    {
        public static string Serialize(object value)
        {
            if (value == null)
            {
                return "null";
            }

            var serializer = CreateSerializer(value.GetType());
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static T Deserialize<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return default(T);
            }

            var serializer = CreateSerializer(typeof(T));
            var bytes = Encoding.UTF8.GetBytes(json);
            using (var stream = new MemoryStream(bytes))
            {
                return (T)serializer.ReadObject(stream);
            }
        }

        private static DataContractJsonSerializer CreateSerializer(Type type)
        {
            var settings = new DataContractJsonSerializerSettings
            {
                UseSimpleDictionaryFormat = true
            };

            return new DataContractJsonSerializer(type, settings);
        }
    }
}

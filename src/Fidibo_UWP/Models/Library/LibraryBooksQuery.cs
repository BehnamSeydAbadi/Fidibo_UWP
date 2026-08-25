using System.Collections.Generic;
using System.Globalization;

namespace Fidibo_UWP.Models.Library
{
    /// <summary>
    /// Query for GET flex/user/library (same params as /library/book/all).
    /// </summary>
    public sealed class LibraryBooksQuery
    {
        public const int DefaultPageSize = 12;

        public string Sort { get; set; }

        public int Offset { get; set; }

        public int Limit { get; set; }

        public string Search { get; set; }

        /// <summary>
        /// Optional tab flag: fidiplus, favorite, read, trash.
        /// Leave null for "all books".
        /// </summary>
        public string TabFilterName { get; set; }

        public int? TabFilterValue { get; set; }

        public static LibraryBooksQuery CreateAllBooks(int offset = 0, string sort = "newest")
        {
            return new LibraryBooksQuery
            {
                Sort = sort,
                Offset = offset,
                Limit = DefaultPageSize
            };
        }

        public string ToQueryString()
        {
            var parts = new List<string>();

            if (!string.IsNullOrWhiteSpace(Sort))
            {
                parts.Add("sort=" + UriEscape(Sort));
            }

            if (!string.IsNullOrWhiteSpace(Search))
            {
                parts.Add("search=" + UriEscape(Search));
            }

            if (!string.IsNullOrWhiteSpace(TabFilterName) && TabFilterValue.HasValue)
            {
                parts.Add(TabFilterName + "=" + TabFilterValue.Value.ToString(CultureInfo.InvariantCulture));
            }

            parts.Add("offset=" + Offset.ToString(CultureInfo.InvariantCulture));
            parts.Add("limit=" + Limit.ToString(CultureInfo.InvariantCulture));

            return "?" + string.Join("&", parts.ToArray());
        }

        private static string UriEscape(string value)
        {
            return System.Uri.EscapeDataString(value ?? string.Empty);
        }
    }
}

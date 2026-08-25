using System.Collections.Generic;

namespace Fidibo_UWP.Models.Library
{
    /// <summary>
    /// Normalized page returned to the UI from the library API.
    /// </summary>
    public sealed class LibraryBooksPage
    {
        public LibraryBooksPage()
        {
            Items = new List<LibraryBook>();
        }

        public List<LibraryBook> Items { get; set; }

        public int Total { get; set; }

        public int Offset { get; set; }

        public int Limit { get; set; }

        public bool HasMore
        {
            get
            {
                if (Items == null || Items.Count == 0)
                {
                    return false;
                }

                return Offset + Items.Count < Total;
            }
        }
    }
}

using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Library
{
    /// <summary>
    /// One library content item from GET flex/user/library (data.result[0].items[]).
    /// </summary>
    [DataContract]
    public sealed class LibraryBook
    {
        [DataMember(Name = "uuid")]
        public string Uuid { get; set; }

        [DataMember(Name = "title")]
        public string Title { get; set; }

        [DataMember(Name = "content_type")]
        public string ContentType { get; set; }

        [DataMember(Name = "cover")]
        public LibraryBookCover Cover { get; set; }

        [DataMember(Name = "badges")]
        public LibraryBookBadges Badges { get; set; }

        [DataMember(Name = "share_url")]
        public string ShareUrl { get; set; }

        public string CoverImageUrl
        {
            get
            {
                return Cover != null ? Cover.Image : null;
            }
        }

        public string DisplayTitle
        {
            get
            {
                return string.IsNullOrWhiteSpace(Title) ? "(بدون عنوان)" : Title;
            }
        }

        public string DisplayContentType
        {
            get
            {
                return string.IsNullOrWhiteSpace(ContentType) ? "کتاب" : ContentType;
            }
        }
    }
}

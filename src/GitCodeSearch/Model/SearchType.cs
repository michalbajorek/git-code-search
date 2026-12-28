using System.ComponentModel;
using System.Linq;

namespace GitCodeSearch.Model;

internal enum SearchType
{
    [Description("Search file content")]
    FileContent = 0,

    [Description("Search commit messages")]
    CommitMessage = 1,
    [Description("Find commits which changed the text")]
    CodeHistory = 2
}

internal static class SearchTypeExtensions
{
    extension(SearchType searchType)
    {
        public string GetDescription()
        {
            var fieldInfo = searchType.GetType().GetField(searchType.ToString());
            var descriptionAttribute = fieldInfo?.GetCustomAttributes(typeof(DescriptionAttribute), false)
                .FirstOrDefault() as DescriptionAttribute;
            return descriptionAttribute?.Description ?? searchType.ToString();
        }
    }
}
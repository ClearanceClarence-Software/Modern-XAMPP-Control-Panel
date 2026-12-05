using System.Text;

namespace XamppControl.Cms;

/// <summary>
/// Works out what a new site's fields start as from the one name the user types: "My Shop" becomes the address
/// my-shop.test, the folder htdocs\my-shop, the database my_shop and the title "My shop".
/// </summary>
public static class SiteNames
{
    /// <summary>The domain added to a name without a dot. Browsers never look ".test" up on the internet.</summary>
    public const string DefaultDomain = ".test";

    /// <summary>The site's host name.</summary>
    /// <param name="name">The name as typed.</param>
    /// <returns>
    /// The name as a host name, with <see cref="DefaultDomain"/> added when it has no dot of its own; empty when the
    /// name holds nothing a host name can.
    /// </returns>
    public static string HostFor(string name)
    {
        string slug = Slug(name);
        bool isComplete = slug.Length == 0 || slug.Contains('.', StringComparison.Ordinal);
        return isComplete ? slug : slug + DefaultDomain;
    }

    /// <summary>The site title a system shows.</summary>
    /// <param name="name">The name as typed.</param>
    /// <returns>
    /// The name's first label with spaces for hyphens and a capital first letter; empty for an empty name.
    /// </returns>
    public static string TitleFor(string name)
    {
        string words = ShortName(name).Replace('-', ' ');
        return words.Length == 0 ? "" : char.ToUpperInvariant(words[0]) + words[1..];
    }

    /// <summary>The folder a new site goes into.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="name">The name as typed.</param>
    /// <returns>A folder named after the site in htdocs; empty for an empty name.</returns>
    public static string FolderFor(string root, string name)
    {
        string folderName = ShortName(name);
        return folderName.Length == 0 ? "" : Path.Combine(root, "htdocs", folderName);
    }

    /// <summary>The database, and the database user, for a new site.</summary>
    /// <param name="name">The name as typed.</param>
    /// <returns>
    /// The name's first label with "_" for "-", which every database name allows; empty for an empty name.
    /// </returns>
    public static string DatabaseFor(string name) => ShortName(name).Replace('-', '_');

    /// <summary>The administrator's email address a new site starts with.</summary>
    /// <param name="name">The name as typed.</param>
    /// <returns>"admin@" and the host name. The address doesn't have to exist; empty for an empty name.</returns>
    public static string EmailFor(string name)
    {
        string host = HostFor(name);
        return host.Length == 0 ? "" : "admin@" + host;
    }

    /// <summary>The first label of the name: "shop" for both "shop" and "shop.test".</summary>
    /// <param name="name">The name as typed.</param>
    /// <returns>The label; empty for an empty name.</returns>
    private static string ShortName(string name) => Slug(name).Split('.')[0];

    /// <summary>The name as a host name.</summary>
    /// <param name="name">The name as typed.</param>
    /// <returns>
    /// Lowercase letters, digits, dots and hyphens. Anything else becomes a hyphen, a run of hyphens becomes one, and
    /// none is left at either end.
    /// </returns>
    private static string Slug(string name)
    {
        var slug = new StringBuilder();
        foreach (char character in name.Trim().ToLowerInvariant())
        {
            bool isAllowed = character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.';
            if (isAllowed)
            {
                slug.Append(character);
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }
        return slug.ToString().Trim('-', '.');
    }
}

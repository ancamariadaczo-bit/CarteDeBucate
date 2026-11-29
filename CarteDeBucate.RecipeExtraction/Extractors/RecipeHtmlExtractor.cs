using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace RecipeExtraction;

/// <summary>
/// Extracts neutral recipe data from visible HTML content.
/// </summary>
public class RecipeHtmlExtractor
{
    /// <summary>
    /// Attempts to extract a recipe from visible HTML headings and sections.
    /// </summary>
    /// <param name="html">The HTML content to inspect.</param>
    /// <param name="url">The source URL associated with the HTML content.</param>
    /// <returns>The extracted recipe, or <see langword="null"/> when no recipe content is found.</returns>
    public ExtractedRecipe? TryExtract(string html, string url)
    {
        HtmlDocument document = new HtmlDocument();
        document.LoadHtml(html);

        string title = ExtractMainTitle(document);

        if (string.IsNullOrWhiteSpace(title))
        {
            title = ExtractTitle(html);
        }

        List<string> ingredients = ExtractSectionItems(
            document,
            startKeywords: RecipeExtractionKeywords.IngredientSectionStartKeywords,
            stopKeywords: RecipeExtractionKeywords.IngredientSectionStopKeywords);

        List<string> steps = ExtractSectionItems(
            document,
            startKeywords: RecipeExtractionKeywords.StepsSectionStartKeywords,
            stopKeywords: RecipeExtractionKeywords.StepsSectionStopKeywords);

        if (ingredients.Count == 0 && steps.Count == 0)
        {
            return null;
        }

        return new ExtractedRecipe
        {
            Name = string.IsNullOrWhiteSpace(title) ? "" : title,
            SourceUrl = url.Trim(),
            ImageUrl = ExtractImageUrl(document, url),
            Ingredients = ingredients,
            Steps = steps
        };
    }

    /// <summary>
    /// Extracts and normalizes the contents of the HTML <c>title</c> element.
    /// </summary>
    /// <param name="html">The HTML content to inspect.</param>
    /// <returns>The normalized title, or an empty string when no title is found.</returns>
    public static string ExtractTitle(string html)
    {
        Match match = Regex.Match(
            html,
            @"<title>\s*(.*?)\s*</title>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);

        if (!match.Success)
        {
            return "";
        }

        string title = match.Groups[1].Value;

        title = WebUtility.HtmlDecode(title);
        title = Regex.Replace(title, @"\s+", " ").Trim();

        return title;
    }

    /// <summary>
    /// Extracts the first valid recipe image URL using common HTML metadata.
    /// </summary>
    public static string? ExtractImageUrl(string html, string url)
    {
        HtmlDocument document = new HtmlDocument();
        document.LoadHtml(html);

        return ExtractImageUrl(document, url);
    }

    private static string? ExtractImageUrl(HtmlDocument document, string url)
    {
        string upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        string lower = "abcdefghijklmnopqrstuvwxyz";
        string[] selectors =
        {
            $"//meta[translate(@property,'{upper}','{lower}')='og:image']",
            $"//meta[translate(@name,'{upper}','{lower}')='twitter:image']",
            "//*[@itemprop='image']",
            "//article//img"
        };

        foreach (string selector in selectors)
        {
            HtmlNodeCollection? nodes =
                document.DocumentNode.SelectNodes(selector);

            if (nodes == null)
            {
                continue;
            }

            foreach (HtmlNode node in nodes)
            {
                string? candidate = GetImageCandidate(node);
                string? normalized =
                    RecipeImageUrlNormalizer.Normalize(candidate, url);

                if (normalized != null)
                {
                    return normalized;
                }
            }
        }

        return null;
    }

    private static string? GetImageCandidate(HtmlNode node)
    {
        foreach (string attributeName in new[] { "content", "src", "href" })
        {
            string? value = node.GetAttributeValue(attributeName, string.Empty);

            if (!string.IsNullOrWhiteSpace(value))
            {
                return HtmlEntity.DeEntitize(value);
            }
        }

        HtmlNode? nestedCandidate = node.SelectSingleNode(
            ".//*[@content or @src or @href]");

        if (nestedCandidate != null)
        {
            return GetImageCandidate(nestedCandidate);
        }

        return null;
    }

    private static string ExtractMainTitle(HtmlDocument document)
    {
        HtmlNode? h1 = document.DocumentNode.SelectSingleNode(RecipeExtractionConstants.H1Tag);

        if (h1 == null)
        {
            return "";
        }

        return CleanText(h1.InnerText);
    }

    private static List<string> ExtractSectionItems(HtmlDocument document, string[] startKeywords, string[] stopKeywords)
    {
        List<string> items = new List<string>();

        HtmlNode? startNode = FindSectionStartNode(document, startKeywords);

        if (startNode == null)
        {
            return items;
        }

        HtmlNode? currentNode = startNode.NextSibling;

        while (currentNode != null)
        {
            string currentText = CleanText(currentNode.InnerText);

            if (IsStopNode(currentNode, currentText, stopKeywords))
            {
                break;
            }

            AddItemsFromNode(currentNode, items);

            currentNode = currentNode.NextSibling;
        }

        return items
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static HtmlNode? FindSectionStartNode(HtmlDocument document, string[] keywords)
    {
        IEnumerable<HtmlNode> candidateNodes = document.DocumentNode
            .Descendants()
            .Where(node => RecipeExtractionConstants.SectionCandidateTags.Contains(node.Name));

        foreach (HtmlNode node in candidateNodes)
        {
            string text = CleanText(node.InnerText);

            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (text.Length > 80)
            {
                continue;
            }

            if (ContainsAnyKeyword(text, keywords))
            {
                return node;
            }
        }

        return null;
    }

    private static bool IsStopNode(HtmlNode node, string text, string[] stopKeywords)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        bool isHeadingLikeNode = RecipeExtractionConstants.HeadingLikeTags.Contains(node.Name);

        if (isHeadingLikeNode && ContainsAnyKeyword(text, stopKeywords))
        {
            return true;
        }

        if (text.Length <= 80 && ContainsAnyKeyword(text, stopKeywords))
        {
            return true;
        }

        return false;
    }

    private static void AddItemsFromNode(HtmlNode node, List<string> items)
    {
        IEnumerable<HtmlNode> listItems = node.SelectNodes(".//li") ?? Enumerable.Empty<HtmlNode>();

        foreach (HtmlNode listItem in listItems)
        {
            string text = CleanText(listItem.InnerText);

            if (!string.IsNullOrWhiteSpace(text))
            {
                items.Add(text);
            }
        }

        if (listItems.Any())
        {
            return;
        }

        string htmlWithLineBreaks = Regex.Replace(
            node.InnerHtml,
            @"<br\s*/?>",
            "\n",
            RegexOptions.IgnoreCase);

        string plainText = HtmlEntity.DeEntitize(Regex.Replace(htmlWithLineBreaks, "<.*?>", " "));

        string[] lines = plainText
            .Split('\n')
            .Select(CleanText)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToArray();

        foreach (string line in lines)
        {
            if (line.Length > 2)
            {
                items.Add(line);
            }
        }
    }

    private static bool ContainsAnyKeyword(string text, string[] keywords)
    {
        string normalizedText = RecipeExtractionTextHelper.NormalizeForSearch(text);

        return keywords.Any(keyword =>
            normalizedText.Contains(RecipeExtractionTextHelper.NormalizeForSearch(keyword)));
    }

    private static string CleanText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }

        string decoded = WebUtility.HtmlDecode(text);
        decoded = Regex.Replace(decoded, @"\s+", " ");

        return decoded.Trim();
    }
}

using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using BogaNet.BWF;
using BogaNet.BWF.Filter;

namespace Web.Validation;

/// <summary>
/// Rejects names with profanity, slurs or hate terms. BogaNet.BadWordFilter brings the word lists for 25 languages;
/// the lists here catch the usual disguises the package misses: l33t digits, separators ("f.u.c.k"),
/// stretched letters ("fuuuck") and accents.
/// shortcut: word lists, not moderation; creative spellings still get through. Upgrade to a moderation
/// service if registration opens to the public.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class CleanNameAttribute : ValidationAttribute
{
    // Harmless words the package's patterns hit ("affe" in Kaffee, "cock", "dreck"): removed before it checks.
    private static readonly Regex Harmless = new(
        @"kaffee|coffee|cocktail|hahn|dreckwasser|schmutzwasser|blasen|analog|analys|therap|scunthorpe",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Lazy<BadWordFilter> Package = new(() =>
    {
        BadWordFilter.Instance.LoadFiles(true, BWFConstants.BWF_LTR);
        BadWordFilter.Instance.LoadFiles(false, BWFConstants.BWF_RTL);
        return BadWordFilter.Instance;
    });

    // Long, unambiguous words: found anywhere, even with everything between the letters removed.
    private static readonly string[] Anywhere =
    [
        "fuck", "cunt", "nigger", "nigga", "faggot", "motherf", "bitch", "whore", "slut", "wanker",
        "bastard", "dildo", "blowjob", "pedophile", "paedophile", "hitler", "swastika",
        "wichser", "hurensohn", "fotze", "schlampe", "kanake", "missgeburt", "arschloch", "scheisse",
        "schwuchtel", "ficker", "drecksau", "judensau", "siegheil", "kinderficker",
    ];

    // Short words that hide inside harmless ones ("class", "cocktail", "Spastik"): only as a whole word.
    private static readonly HashSet<string> WholeWord =
    [
        "ass", "arse", "shit", "shite", "dick", "cock", "piss", "tits", "titties", "fag", "fags", "porn", "porno",
        "sex", "rape", "rapist", "retard", "retarded", "nazi", "nazis", "heil", "kys", "kkk", "isis", "fuk", "asshole", "twat", "prick", "pussy",
        "boobs", "cum", "anal", "arsch", "fick", "ficken", "hure", "nutte", "spast", "spasti", "mongo", "neger",
        "schwanz", "pimmel", "penis", "vagina", "muschi", "kacke", "titten", "behindert", "zigeuner",
    ];

    private static readonly Dictionary<char, char> Leet = new()
    {
        ['0'] = 'o', ['1'] = 'i', ['!'] = 'i', ['|'] = 'i', ['3'] = 'e', ['4'] = 'a', ['@'] = 'a',
        ['5'] = 's', ['$'] = 's', ['7'] = 't', ['8'] = 'b', ['9'] = 'g', ['ß'] = 's',
    };

    public CleanNameAttribute() : base("Please choose a different name.") { }

    public override bool IsValid(object? value) =>
        value is not string text || !IsOffensive(text);

    public static bool IsOffensive(string text)
    {
        var letters = Normalize(text);

        // Every language the package knows, on the name as typed and with l33t and accents undone ("n1gg3r").
        if (Package.Value.Contains(Harmless.Replace(text, " ")) || Package.Value.Contains(Harmless.Replace(letters, " ")))
            return true;

        // "f.u.c.k" and "fuuuck": all separators gone, repeated letters collapsed.
        var squashed = Collapse(new string(letters.Where(char.IsLetter).ToArray()));
        if (Anywhere.Any(word => squashed.Contains(Collapse(word), StringComparison.Ordinal)))
            return true;

        var words = Regex.Split(letters, @"\P{L}+");
        return words.Any(w => WholeWord.Contains(w) || WholeWord.Contains(Collapse(w)));
    }

    /// <summary>Lower case, accents off ("ä" -> "a"), l33t digits and symbols mapped to the letters they stand for.</summary>
    private static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(Leet.GetValueOrDefault(c, c));
        }
        return builder.ToString();
    }

    private static string Collapse(string word)
    {
        var builder = new StringBuilder(word.Length);
        foreach (var c in word)
            if (builder.Length == 0 || builder[^1] != c) builder.Append(c);
        return builder.ToString();
    }
}


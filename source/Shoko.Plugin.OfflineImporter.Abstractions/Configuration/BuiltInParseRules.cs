using System;
using System.Collections.Generic;
using System.Linq;

namespace Shoko.Plugin.OfflineImporter.Abstractions.Configuration;

/// <summary>
/// The parsing rules the importer ships with, in the order it runs them.
/// </summary>
/// <remarks>
/// A rule in the settings naming one of them in its
/// <see cref="CustomParseRule.BuiltIn"/> follows it: its name, type, regular
/// expression, case sensitivity and path setting are the built-in rule's, and
/// are brought up to date whenever the settings are read. A new built-in rule
/// is added to stored settings once, by a migration in
/// <see cref="ConfigurationMigrations"/>; a removed one stays removed.
/// </remarks>
internal static class BuiltInParseRules
{
    /// <summary>
    /// The name of the rule reading the episode marks written in Japanese or
    /// Chinese, as in <c>第1巻</c>, <c>第01話</c> or <c>第2期 第3話</c>, with
    /// full-width digits or kanji numerals.
    /// </summary>
    public const string Cjk = "cjk";

    /// <summary>
    /// The name of the rule reading the episode marks written in Latin
    /// script, as in <c>Show - 01</c>, <c>S01E02</c> or <c>Vol. 3</c>. Named
    /// <c>default</c> before the built-in rules were kept apart from the
    /// custom ones.
    /// </summary>
    public const string Latin = "latin";

    private const string CjkEpisodeMarkRegex = @"(?<pre>.*?)[\._ ]*(?:-[\._ ]*)?(?:第[\._ ]*(?<season>[0-9０-９]+|[〇零一二三四五六七八九十]+)[\._ ]*期[\._ ]*(?:-[\._ ]*)?)?第[\._ ]*(?<episode>[0-9０-９]+(?:[-－][0-9０-９]+)?|[〇零一二三四五六七八九十百]+)[\._ ]*[巻卷話话集回](?:[\._ ]*v(?<version>[0-9]{1,2}))?[\._ ]*(?:-[\._ ]*)?(?<post>.+)?\.(?<extension>[a-z0-9]{1,10})";

    private const string LatinEpisodeMarkRegex = @"(?<pre>.*?(?<!(?:PV|CM|Preview|Trailer|Commercial|Menu|Jump Festa Special)[\._ ]*(-[\._ ]*)?))[\._ ]*(?:-[\._ ]*)?(?<=\b|_)(?:(?:s(?<season>\d+(?!\d+)))?(?:(?:OVA|OAD)[\._ ]*|Vol(?:\.|ume)[\._ ]*|(?<=\b|_)(?<isOther>o)|e(?:p(?:isode|s)?)?[\._ ]*|(?=(?:\d+(?:(?!-?\d+[pi])-\d+?|\.5)?)(?:v\d{1,2})?(?:[\._ ]*END(?=\b|_))?[\._ ]*\.[a-z0-9]{1,10}$)|(?<=[\._ ]*-[\._ ]*)(?=(?:\d+(?:(?!-\d+[pi])-\d+?|\.5)?)(?:[\._ ]*END(?=\b|_))?[\._ ]*(?:[\._ ]*-[\._ ]*|[\[\({「]))|(?<=[\._ ]*-[\._ ]*)(?=(?:(?!(?:19|2[01])\d{2})\d+(?:(?!-\d+[pi])-\d+?|\.5)?)(?![\._ ]*-[\._ ]*))|(?=(?:(?!\d+[\. _]\(\d{4}\))\d+(?:(?!-\d+[pi])-\d+?|\.5)?)(?:v\d{1,2})?(?:[\._ ]*END(?=\b|_))?[\._ ]*[\[\({「])|(?<=s\d+) )(?<episode>\d+(?:(?!-\d+[pi])-\d+?|\.5)?)(?!(?:\.\d)?(?:\]|\))|-(?!\d+[pi])\d+|(?<!(?:e(?:pisode|ps?)?)?\k<episode>)[\._ ]*(?:OVA|OAD)| (?:nc)?(?:ed|op))|(?<!jump[\. _]festa[\. _])s(?:p(?:ecials?)?)?[ \.]?(?<specialNumber>\d+(?!(?:\.\d)?(?:\]|\))| \d+|[\. _]?-[\. _]?(?:E(?:p(?:isode)?)?[\. _]?)?\d+))(?![\. _-]*(?:nc)?(?:ed|op))|(?<=\b|_)(?<![a-z0-9])(?:s(?<season>\d+(?!\d+))(?:[\. _]*-)?[\. _]*)?(?:(?<isCreditless>nc|[Cc]reditless|NC)[\s_.]*)?(?<isThemeSong>ED|OP|Opening|Ending)(?![a-z]{2,})(?:[\._ ]*(?<episode>\d+(?!\d*p)))?(?<themeSuffix>(?<=(?:OP|ED)(?:[\._ ]*\d+)?)(?:\.\d+|[a-z]))?(?=\b|_))(?:v(?<version>\d{1,2}))?(?=\b|_)(?:[\._ ]*END)?[\._ ]*(?:-[\._ ]*)?(?<post>.+)?\.(?<extension>[a-z0-9]{1,10})";

    private static readonly (string Name, string Label, CustomRuleType Type, string Regex)[] _rules =
    [
        ("anti-timestamp", "Anti-Timestamp", CustomRuleType.Deny, @"^\d{4}[._:\- ]\d{2}[._:\- ]\d{2}[._:\- T]\d{2}[._:\- ]\d{2}[._:\- ]\d{2}(?:[._:\- ]\d{1,6})?(?:Z|[+-]\d{2}:?\d{2})?\.(?<extension>[a-zA-Z0-9_\-+]+)$"),
        ("trash-anime", "TRaSH Anime", CustomRuleType.Default, @"^(?<showName>.+?(?: \((?<year>\d{4})\))) - (?:(?<isSpecial>S00?)|S\d+)E\d+(?:-E?\d+)? - (?<episode>\d+(?:-\d+)?) - (?<episodeName>.+?(?=\[)).*?(?:-(?<releaseGroup>[^\[\] ]+))?\s*\.(?<extension>[a-zA-Z0-9_\-+]+)$"),
        ("pipes", "Pipes", CustomRuleType.PrePost, @"[\|｜] (?<pre>.*) Season (?<season>\d+) Episode (?<episode>\d+)(?<post>.+)?\.(?<extension>[a-z0-9]{1,10})$"),
        (Cjk, "CJK", CustomRuleType.PrePost, "^" + CjkEpisodeMarkRegex + "$"),
        (Latin, "Latin", CustomRuleType.PrePost, "^" + LatinEpisodeMarkRegex + "$"),
        ("brackets-1", "Brackets (1)", CustomRuleType.Default, @"^\[(?<releaseGroup>[^\]\n]+)\](?:\[[^\]\n]+\]){0,2}\[(?<showName>[^\]\n]+)\]\[(?<year>\d{4})\]\[(?<episode>\d+)\](?:\[[^\]\n]+\]){0,3}\.(?<extension>[a-zA-Z0-9_\-+]+)$"),
        ("brackets-2", "Brackets (2)", CustomRuleType.Default, @"^\[(?<releaseGroup>[^\]\n]+)\](?:\[[^\]\n]+\]){0,2}\[(?<showName>[^\]\n]+)\]\[(?<episode>\d+)\](?:\[[^\]\n]+\]){0,3}\.(?<extension>[a-zA-Z0-9_\-+]+)$"),
        ("reversed-1", "Reversed (1)", CustomRuleType.Default, @"^\[?(?<episode>\d+)\s*-\s*(?<showName>[^[]+)\]\s*(?:\[[^\]]*\])*\.(?<extension>[a-zA-Z0-9_\-+]+)$"),
        ("kamba-special", "Kamba Special", CustomRuleType.PrePost, @"^(?<pre>.+)? (?<episode>\d+) (?<post>.+)?\.(?<extension>[a-z0-9]{1,10})$"),
        ("fallback", "Fallback", CustomRuleType.Fallback, @"^(?<fallback>.+)\.(?<extension>[a-zA-Z0-9_\-+]+)$"),
    ];

    /// <summary>
    /// The names of the built-in rules, in the order the importer runs them.
    /// </summary>
    public static IReadOnlyList<string> Names { get; } = [.. _rules.Select(rule => rule.Name)];

    /// <summary>
    /// The names of the built-in rules with the labels shown for them, in the
    /// order the importer runs them.
    /// </summary>
    public static IReadOnlyList<(string Name, string Label)> Labels { get; } = [.. _rules.Select(rule => (rule.Name, rule.Label))];

    /// <summary>
    /// Makes a new copy of every built-in rule, in the order the importer
    /// runs them, each following its built-in rule.
    /// </summary>
    /// <returns>The rules.</returns>
    public static List<CustomParseRule> Create()
        => [.. _rules.Select(rule => Create(rule.Name, rule.Type, rule.Regex))];

    /// <summary>
    /// Makes a new copy of a built-in rule, following it.
    /// </summary>
    /// <param name="name">The built-in rule's name.</param>
    /// <returns>The rule, or <c>null</c> when no built-in rule has the name.</returns>
    public static CustomParseRule? Create(string name)
        => Array.FindIndex(_rules, rule => rule.Name == name) is >= 0 and var index
            ? Create(_rules[index].Name, _rules[index].Type, _rules[index].Regex)
            : null;

    private static CustomParseRule Create(string name, CustomRuleType type, string regex)
        => new() { Name = name, BuiltIn = name, Type = type, Regex = regex };
}

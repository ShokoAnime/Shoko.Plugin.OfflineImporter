using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Shoko.Plugin.OfflineImporter.Abstractions.Configuration;

/// <summary>
/// The migrations of a stored <see cref="OfflineImporterConfiguration"/>, by
/// the version they bring it to. Each runs once, on a configuration stored
/// before its version; append new ones, never change old ones.
/// </summary>
internal static class ConfigurationMigrations
{
    private static readonly SortedDictionary<int, Action<JObject>> _migrations = new()
    {
        [1] = MigrateForcedAnidbIDs,
        [2] = MigrateShippedRulesToBuiltInRules,
        [3] = root => AddBuiltInRule(root, BuiltInParseRules.Cjk),
    };

    /// <summary>
    /// The current version, that of the last migration.
    /// </summary>
    public static int Version => _migrations.Keys.Max();

    /// <summary>
    /// Runs the migrations for the versions after the stored one, then gives
    /// every rule following a built-in rule its current definition, or makes
    /// it the user's when the built-in rule is gone.
    /// </summary>
    /// <param name="config">The stored configuration.</param>
    /// <returns>The configuration, rewritten if anything needed it.</returns>
    public static string Apply(string config)
    {
        JObject root;
        try
        {
            root = JObject.Parse(config);
        }
        catch (JsonReaderException)
        {
            return config;
        }

        var original = root.DeepClone();
        var version = root[nameof(OfflineImporterConfiguration.ConfigurationVersion)] is { Type: JTokenType.Integer } stored ? stored.Value<int>() : 0;
        foreach (var (_, migrate) in _migrations.Where(pair => pair.Key > version))
            migrate(root);
        root[nameof(OfflineImporterConfiguration.ConfigurationVersion)] = Math.Max(version, Version);

        foreach (var rule in Rules(root))
            RefreshBuiltInRule(rule);

        return JToken.DeepEquals(original, root) ? config : root.ToString(Formatting.Indented);
    }

    private static IEnumerable<JObject> Rules(JObject root)
        => root[nameof(OfflineImporterConfiguration.ParseRules)] is JArray rules ? rules.OfType<JObject>() : [];

    /// <summary>
    /// Gives a rule following a built-in rule its current definition, or
    /// makes it the user's when the built-in rule is gone.
    /// </summary>
    private static void RefreshBuiltInRule(JObject rule)
    {
        if (rule[nameof(CustomParseRule.BuiltIn)] is not { Type: JTokenType.String } name)
            return;

        if (BuiltInParseRules.Create(name.Value<string>()!) is not { } builtIn)
        {
            rule[nameof(CustomParseRule.BuiltIn)] = null;
            return;
        }

        rule[nameof(CustomParseRule.Name)] = builtIn.Name;
        rule[nameof(CustomParseRule.Key)] = builtIn.Name;
        rule[nameof(CustomParseRule.Type)] = JToken.FromObject(builtIn.Type);
        rule[nameof(CustomParseRule.Regex)] = builtIn.Regex;
        rule[nameof(CustomParseRule.IsCaseSensitive)] = builtIn.IsCaseSensitive;
        rule[nameof(CustomParseRule.UsePath)] = builtIn.UsePath;
    }

    /// <summary>
    /// Version 1, from before 2.0.0: a parsing rule's <c>ForcedAnidbAnimeId</c>
    /// and <c>ForcedAnidbEpisodeId</c> become one <c>anidb</c> entry in its
    /// <c>ForcedIDs</c>, as <c>a123,e456</c>.
    /// </summary>
    private static void MigrateForcedAnidbIDs(JObject root)
    {
        foreach (var rule in Rules(root))
        {
            var anime = rule["ForcedAnidbAnimeId"];
            var episode = rule["ForcedAnidbEpisodeId"];
            if (anime is null && episode is null)
                continue;

            rule.Remove("ForcedAnidbAnimeId");
            rule.Remove("ForcedAnidbEpisodeId");
            var values = new List<string>();
            if (anime is { Type: JTokenType.Integer } && anime.Value<int>() > 0)
                values.Add($"a{anime.Value<int>()}");
            if (episode is { Type: JTokenType.Integer } && episode.Value<int>() > 0)
                values.Add($"e{episode.Value<int>()}");
            if (rule[nameof(CustomParseRule.ForcedIDs)] is not JArray forced)
                rule[nameof(CustomParseRule.ForcedIDs)] = forced = [];
            if (values.Count > 0)
                forced.Add(new JObject { ["Source"] = "anidb", ["IDs"] = string.Join(',', values) });
        }
    }

    /// <summary>
    /// The rules the importer shipped as plain rules before version 2, by the
    /// name they were stored under, with the built-in rule each became.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> _shippedRules = new Dictionary<string, string>
    {
        ["anti-timestamp"] = "anti-timestamp",
        ["trash-anime"] = "trash-anime",
        ["pipes"] = "pipes",
        ["default"] = BuiltInParseRules.Latin,
        ["brackets-1"] = "brackets-1",
        ["brackets-2"] = "brackets-2",
        ["reversed-1"] = "reversed-1",
        ["kamba-special"] = "kamba-special",
        ["fallback"] = "fallback",
    };

    /// <summary>
    /// Version 2: a stored rule identical to one the importer shipped follows
    /// that built-in rule, <c>default</c> becoming <c>latin</c>; an edited one
    /// stays the user's.
    /// </summary>
    private static void MigrateShippedRulesToBuiltInRules(JObject root)
    {
        foreach (var rule in Rules(root))
            rule[nameof(CustomParseRule.BuiltIn)] = FindShippedRule(rule);
    }

    private static string? FindShippedRule(JObject rule)
    {
        if (rule[nameof(CustomParseRule.Name)]?.Value<string>() is not { } name || !_shippedRules.TryGetValue(name, out var builtInName) || BuiltInParseRules.Create(builtInName) is not { } builtIn)
            return null;

        CustomRuleType? type;
        try
        {
            type = rule[nameof(CustomParseRule.Type)]?.ToObject<CustomRuleType>();
        }
        catch (JsonException)
        {
            return null;
        }

        return type == builtIn.Type &&
            rule[nameof(CustomParseRule.Regex)]?.Value<string>() == builtIn.Regex &&
            (rule[nameof(CustomParseRule.IsCaseSensitive)]?.Value<bool?>() ?? false) == builtIn.IsCaseSensitive &&
            (rule[nameof(CustomParseRule.UsePath)]?.Value<bool?>() ?? false) == builtIn.UsePath
                ? builtInName
                : null;
    }

    /// <summary>
    /// Adds a new built-in rule, unless a rule already has its name: before
    /// the first rule following a built-in rule shipped after it, else after
    /// the last one following a built-in rule shipped before it, else at the
    /// end.
    /// </summary>
    private static void AddBuiltInRule(JObject root, string name)
    {
        if (root[nameof(OfflineImporterConfiguration.ParseRules)] is not JArray rules)
            return;
        if (rules.OfType<JObject>().Any(rule => rule[nameof(CustomParseRule.Name)]?.Value<string>() == name || rule[nameof(CustomParseRule.BuiltIn)]?.Value<string>() == name))
            return;

        var names = BuiltInParseRules.Names.ToList();
        var index = names.IndexOf(name);
        int PositionOf(JToken rule)
            => rule[nameof(CustomParseRule.BuiltIn)]?.Value<string>() is { } builtIn ? names.IndexOf(builtIn) : -1;

        var position = rules.Count;
        for (var at = 0; at < rules.Count; at++)
        {
            if (PositionOf(rules[at]) > index)
            {
                position = at;
                break;
            }
        }

        if (position == rules.Count)
        {
            for (var at = rules.Count - 1; at >= 0; at--)
            {
                if (PositionOf(rules[at]) is >= 0 and var shipped && shipped < index)
                {
                    position = at + 1;
                    break;
                }
            }
        }

        rules.Insert(position, JObject.FromObject(BuiltInParseRules.Create(name)!));
    }
}

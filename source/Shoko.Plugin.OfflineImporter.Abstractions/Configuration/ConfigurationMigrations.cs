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
    };

    /// <summary>
    /// The current version, that of the last migration.
    /// </summary>
    public static int Version => _migrations.Keys.Max();

    /// <summary>
    /// Runs the migrations for the versions after the stored one.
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

        return JToken.DeepEquals(original, root) ? config : root.ToString(Formatting.Indented);
    }

    private static IEnumerable<JObject> Rules(JObject root)
        => root[nameof(OfflineImporterConfiguration.ParseRules)] is JArray rules ? rules.OfType<JObject>() : [];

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
}

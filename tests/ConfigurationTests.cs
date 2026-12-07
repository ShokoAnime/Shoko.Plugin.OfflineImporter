using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Shoko.Abstractions.Config.Attributes;
using Shoko.Plugin.OfflineImporter.Abstractions.Configuration;
using Shoko.Plugin.OfflineImporter.Configuration;
using Xunit;

namespace Shoko.Plugin.OfflineImporter.Tests;

public class ConfigurationTests
{
    // As the server reads and writes plugin configurations.
    private static readonly JsonSerializerSettings _settings = new()
    {
        Formatting = Formatting.Indented,
        DefaultValueHandling = DefaultValueHandling.Include,
        ObjectCreationHandling = ObjectCreationHandling.Replace,
        MissingMemberHandling = MissingMemberHandling.Ignore,
        Converters = [new StringEnumConverter()],
    };

    [Theory]
    [InlineData("offline-importer.json")]
    [InlineData("offline-importer-auto-match.json")]
    public void StoredConfiguration_RoundTrips(string fixture)
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        var stored = JObject.Parse(OfflineImporterConfiguration.ApplyMigrations(text, null!));
        stored.Remove("$schema");

        var configuration = JsonConvert.DeserializeObject<OfflineImporterConfiguration>(stored.ToString(), _settings)!;
        var written = JObject.Parse(JsonConvert.SerializeObject(configuration, _settings));

        // Newer than the stored file, so written with its default.
        Assert.Equal(new JObject(), written["PreferredReleaseGroups"]);
        written.Remove("PreferredReleaseGroups");

        Assert.NotEmpty(configuration.ParseRules);
        Assert.True(JToken.DeepEquals(stored, written), written.ToString());
    }

    [Fact]
    public void Migration_TurnsForcedAnidbIDsIntoForcedIDs()
    {
        var stored = new JObject
        {
            ["ParseRules"] = new JArray
            {
                new JObject { ["Name"] = "both", ["ForcedAnidbAnimeId"] = 123, ["ForcedAnidbEpisodeId"] = 456 },
                new JObject { ["Name"] = "anime", ["ForcedAnidbAnimeId"] = 123, ["ForcedAnidbEpisodeId"] = null },
                new JObject { ["Name"] = "none", ["ForcedAnidbAnimeId"] = null, ["ForcedAnidbEpisodeId"] = null },
            },
        };

        var migrated = JObject.Parse(OfflineImporterConfiguration.ApplyMigrations(stored.ToString(), null!));
        var configuration = JsonConvert.DeserializeObject<OfflineImporterConfiguration>(migrated.ToString(), _settings)!;

        Assert.DoesNotContain("ForcedAnidb", migrated.ToString());
        Assert.Equal(["a123,e456"], configuration.ParseRules[0].ForcedIDs.Select(forced => $"{forced.IDs}"));
        Assert.Equal(["anidb"], configuration.ParseRules[0].ForcedIDs.Select(forced => forced.Source));
        Assert.Equal(["a123"], configuration.ParseRules[1].ForcedIDs.Select(forced => forced.IDs));
        Assert.Empty(configuration.ParseRules[2].ForcedIDs);
    }

    private static JObject Migrate(JObject stored)
        => JObject.Parse(OfflineImporterConfiguration.ApplyMigrations(stored.ToString(), null!));

    private static JObject Fixture(string fixture = "offline-importer.json")
        => JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture)));

    private static List<(string? Name, string? BuiltIn)> Rules(JObject configuration)
        => [.. configuration["ParseRules"]!.OfType<JObject>().Select(rule => (rule.Value<string>("Name"), rule.Value<string>("BuiltIn")))];

    [Fact]
    public void Migration_TurnsTheShippedRulesIntoBuiltInRules_AndAddsTheNewOnes()
    {
        var migrated = Migrate(Fixture());

        Assert.Equal(
            [
                ("anti-timestamp", "anti-timestamp"),
                ("trash-anime", "trash-anime"),
                ("pipes", "pipes"),
                ("cjk", "cjk"),
                ("latin", "latin"),
                ("brackets-1", "brackets-1"),
                ("brackets-2", "brackets-2"),
                ("reversed-1", "reversed-1"),
                ("kamba-special", "kamba-special"),
                ("fallback", "fallback"),
            ],
            Rules(migrated)
        );
        Assert.Equal(ConfigurationMigrations.Version, migrated.Value<int>("ConfigurationVersion"));
    }

    [Fact]
    public void Migration_KeepsAnEditedShippedRuleAsTheUsers()
    {
        var stored = Fixture();
        var rules = (JArray)stored["ParseRules"]!;
        var stock = rules.OfType<JObject>().Single(rule => rule.Value<string>("Name") == "default");
        stock["Regex"] = stock.Value<string>("Regex") + "?";

        var migrated = Migrate(stored);

        var names = Rules(migrated);
        Assert.Contains(("default", null), names);
        Assert.DoesNotContain(names, rule => rule.Name == "latin");
        // Added after the edited rule, before the next built-in rule it follows.
        Assert.Equal(names.IndexOf(("default", null)) + 1, names.IndexOf(("cjk", "cjk")));
    }

    [Fact]
    public void Migration_BringsBuiltInRulesUpToDate_AndLeavesRemovedOnesOut()
    {
        var configuration = new OfflineImporterConfiguration();
        configuration.ParseRules.RemoveAll(rule => rule.Name is "pipes" or "cjk");
        var latin = configuration.ParseRules.Single(rule => rule.Name == "latin");
        latin.Regex = "^old$";
        latin.ForcedIDs = [new() { Source = "anidb", IDs = "a1" }];
        configuration.ParseRules.Add(new() { Name = "gone", BuiltIn = "gone", Regex = "^gone$" });

        var migrated = Migrate(JObject.Parse(JsonConvert.SerializeObject(configuration, _settings)));
        var rules = migrated["ParseRules"]!.OfType<JObject>().ToDictionary(rule => rule.Value<string>("Name")!);

        Assert.Equal(BuiltInParseRules.Create("latin")!.Regex, rules["latin"].Value<string>("Regex"));
        Assert.Equal("a1", rules["latin"]["ForcedIDs"]![0]!.Value<string>("IDs"));
        Assert.False(rules.ContainsKey("cjk"));
        Assert.False(rules.ContainsKey("pipes"));
        Assert.Equal(JTokenType.Null, rules["gone"]["BuiltIn"]!.Type);
        Assert.Equal("^gone$", rules["gone"].Value<string>("Regex"));
    }

    [Fact]
    public void Migration_AddsANewBuiltInRuleOnce()
    {
        var configuration = new OfflineImporterConfiguration { ConfigurationVersion = 2 };
        configuration.ParseRules.RemoveAll(rule => rule.Name == "cjk");
        var stored = JObject.Parse(JsonConvert.SerializeObject(configuration, _settings));

        var migrated = Migrate(stored);
        var names = Rules(migrated).Select(rule => rule.Name).ToList();

        Assert.Equal(names.IndexOf("latin") - 1, names.IndexOf("cjk"));
        Assert.Equal(ConfigurationMigrations.Version, migrated.Value<int>("ConfigurationVersion"));
    }

    [Fact]
    public void Validation_RefusesAnEditedBuiltInRule_AndAnUnknownOne()
    {
        var configuration = new OfflineImporterConfiguration();
        configuration.ParseRules[0].Regex = "^edited$";
        configuration.ParseRules.Add(new() { Name = "mine", BuiltIn = "nope", Regex = "^x$" });

        var errors = OfflineImporterConfiguration.Validate(configuration, null!, null!);

        Assert.Equal(["ParseRules[0].BuiltIn", $"ParseRules[{configuration.ParseRules.Count - 1}].BuiltIn"], errors.Keys);
    }

    [Fact]
    public void Migration_LeavesACurrentConfigurationAlone()
    {
        var current = JsonConvert.SerializeObject(new OfflineImporterConfiguration(), _settings);
        Assert.Same(current, OfflineImporterConfiguration.ApplyMigrations(current, null!));
    }

    [Theory]
    [InlineData("\"Parody\"")]
    [InlineData("\"parody\"")]
    public void StoredParody_StillReads(string json)
        => Assert.Equal(AutoMatchEpisodeRangeType.Parody, JsonConvert.DeserializeObject<AutoMatchEpisodeRangeType>(json));

    [Fact]
    public void StoredConfiguration_KeepsItsFileName()
        => Assert.Equal("offline-importer", typeof(OfflineImporterConfiguration).GetCustomAttribute<StorageLocationAttribute>()?.FileName);
}

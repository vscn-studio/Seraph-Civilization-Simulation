using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace SeraphCivilizationSimulation;

// Run after the JSON patches (0.05), before Vintage Story registers types (0.2).
public sealed class PackLightingAssets : ModSystem
{
    public override double ExecuteOrder() => 0.12;
    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;

    public override void AssetsLoaded(ICoreAPI api)
    {
        if (api.ModLoader.IsModEnabled("easybuilding"))
        {
            if (api.ModLoader.IsModEnabled("bricklayers"))
                Edit(api, "game:recipes/grid/stackedbamboo.json", root => root["output"]!["quantity"] = 1);
            Edit(api, "game:recipes/grid/roofing.json", root =>
            {
                foreach (var r in root.Children<JObject>())
                {
                    var ingredient = (string?)r["ingredients"]?["H"]?["code"];
                    var result = (string?)r["output"]?["code"];
                    if (ingredient == "*-thatch-*" && result == "thatch") r["output"]!["quantity"] = 1;
                    if (ingredient == "hay-normal-ud" && result?.Contains("-thatch-") == true)
                        r["output"]!["quantity"] = 2;
                }
            });
        }

        if (api.ModLoader.IsModEnabled("bricklayers"))
        {
            foreach (var asset in api.Assets.GetMany("recipes/grid/", "bricklayers"))
            {
                string path = asset.Location.Path;
                if (path.Contains("/glassbatch/glassbatch_luminous_") || path.Contains("/recycle/glass_luminous_"))
                    asset.Data = Encoding.UTF8.GetBytes("[]");
            }
            Edit(api, "bricklayers:blocktypes/glass/full-luminous.json", root => RetireGlass((JObject)root));
            Edit(api, "bricklayers:itemtypes/resource/glassbatch_luminous.json", root => RetireGlass((JObject)root));
            Edit(api, "game:config/tradelists/trader-glass.json", root =>
            {
                foreach (var entry in ((JObject)root).Descendants().OfType<JObject>().Where(e =>
                    ((string?)e["code"])?.StartsWith("bricklayers:glassluminous-", StringComparison.Ordinal) == true).ToList())
                    entry.Remove();
            });
        }

        if (api.ModLoader.IsModEnabled("primitivesurvival"))
        {
            foreach (string entity in new[] { "air/willowisp", "water/bioluminescent", "land/fireflies", "land/livingdead", "land/skullofthedead" })
                Edit(api, $"primitivesurvival:entities/{entity}.json", root =>
                {
                    foreach (var property in ((JObject)root).Descendants().OfType<JProperty>())
                        if (property.Name.Equals("lightHsv", StringComparison.OrdinalIgnoreCase)
                            && property.Value is JArray { Count: 3 } light && (int)light[2] > 3)
                            light[2] = 3;
                });
        }

        if (!api.ModLoader.IsModEnabled("candela")) return;
        Edit(api, "candela:itemtypes/candle-tallow.json", root => root["lightHsv"] = new JArray(0, 0, 0));
        if (api.ModLoader.IsModEnabled("primitivesurvival"))
            Lamp(api, "primitivesurvival:blocktypes/wood/woodlantern.json", "VsscpWoodLamp");
        if (api.ModLoader.IsModEnabled("bricklayers"))
            Lamp(api, "bricklayers:blocktypes/clay/oillampporcelain.json", "VsscpOilLamp");
        // Other systems may have changed the mapping since Start. Never publish an unresolved item class.
        if (PackLightingSystem.EnsureLampItem(api))
        {
            if (api.ModLoader.IsModEnabled("shipwright"))
            {
                Lamp(api, "shipwright:itemtypes/attachments/shiplantern.json", PackLightingSystem.LampItemClass);
                Lamp(api, "shipwright:itemtypes/attachments/boatdeco-punter.json", PackLightingSystem.LampItemClass);
            }
            if (api.ModLoader.IsModEnabled("cartwrightscaravan"))
                Lamp(api, "cartwrightscaravan:itemtypes/wearable/cartsmetalextra.json", PackLightingSystem.LampItemClass);
        }
        Edit(api, "game:blocktypes/groundstorage.json", root =>
            ((JArray)root["entityBehaviors"]!).Add(new JObject { ["name"] = "VsscpStoredLamp" }));
    }

    private static void Lamp(ICoreAPI api, string path, string type) => Edit(api, path, root =>
    {
        root["class"] = type;
        if (type != PackLightingSystem.LampItemClass) root["entityClass"] = "VsscpLamp";
        if (path.Contains("boatdeco"))
            root["lightHsvByType"]!["*lanterns-*"] = new JArray(7, 3, 18);
    });

    private static void RetireGlass(JObject obj)
    {
        // Keep variant groups and codes intact for placed blocks, chiseled materials and stored stacks.
        obj["creativeinventory"] = new JObject();
        obj.Remove("combustiblePropsByType");
        obj.Remove("vertexFlagsByType");
        foreach (var glow in obj.Descendants().OfType<JProperty>().Where(p => p.Name == "glowLevel").ToList())
            glow.Value = 0;
        // The old light values are needed to clear light already saved in chunks.
        foreach (var attrs in obj.Properties().Where(p => p.Name.Equals("attributesByType", StringComparison.OrdinalIgnoreCase)))
            foreach (var variant in attrs.Value.Children<JProperty>())
                ((JObject)variant.Value)["handbook"] = new JObject { ["exclude"] = true };
        obj["attributes"] ??= new JObject();
        obj["attributes"]!["handbook"] = new JObject { ["exclude"] = true };
    }

    private static void Edit(ICoreAPI api, string path, Action<JToken> edit)
    {
        var asset = api.Assets.TryGet(new AssetLocation(path));
        if (asset == null) return;
        var data = JToken.Parse(asset.ToText());
        edit(data);
        asset.Data = Encoding.UTF8.GetBytes(data.ToString(Formatting.None));
    }
}

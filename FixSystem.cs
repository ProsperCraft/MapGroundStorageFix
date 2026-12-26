using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace MapGroundStorageFix;

public sealed class FixSystem : ModSystem
{
    private Harmony? harmony;
    private bool active;
    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;
    public override double ExecuteOrder() => 1.1;

    public override void StartClientSide(ICoreClientAPI api)
    {
        api.ChatCommands.Create("mapstoragefix").WithDescription("Ground-storage map crash fix status")
            .HandleWith(_ => TextCommandResult.Success($"Map Ground Storage Fix: {(active ? "active" : "inactive (see client-main.log)")}; recovered color lookups: {MapColorGuard.Recovered}."));
        try
        {
            harmony = new Harmony(MapColorGuard.HarmonyId);
            MapColorGuard.Logger = api.Logger;
            MapColorGuard.Install(harmony);
            active = true;
            api.Logger.Notification("[Map Ground Storage Fix] 1.0.1 active; protecting world-map ground-storage color lookups.");
        }
        catch (Exception ex)
        {
            harmony?.UnpatchAll(MapColorGuard.HarmonyId);
            MapColorGuard.Logger = null;
            api.Logger.Error("[Map Ground Storage Fix] Inactive; patch installation failed: {0}", ex);
        }
    }

    public override void Dispose()
    {
        harmony?.UnpatchAll(MapColorGuard.HarmonyId);
        MapColorGuard.Logger = null;
        active = false;
        base.Dispose();
    }
}

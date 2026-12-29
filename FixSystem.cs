using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace MapGroundStorageFix;

public sealed class FixSystem : ModSystem
{
    private bool mapActive, particlesActive;
    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;
    public override double ExecuteOrder() => 1.1;

    public override void StartClientSide(ICoreClientAPI api)
    {
        api.ChatCommands.Create("mapstoragefix").WithDescription("Ground-storage crash fix status")
            .HandleWith(_ => TextCommandResult.Success(
                $"Map Ground Storage Fix {Mod.Info.Version}: map colors {State(mapActive)}, recovered {MapColorGuard.Recovered}; pile particles {State(particlesActive)}, recovered {ParticleGuard.Recovered}."));
        MapColorGuard.Logger = ParticleGuard.Logger = api.Logger;
        // Installed separately, so one failing does not switch the other off.
        mapActive = Try(api, "world-map colors", MapColorGuard.HarmonyId, MapColorGuard.Install);
        particlesActive = Try(api, "pile particles", ParticleGuard.HarmonyId, ParticleGuard.Install);
    }

    private static string State(bool active) => active ? "active" : "inactive (see client-main.log)";

    private bool Try(ICoreClientAPI api, string what, string id, Action<Harmony> install)
    {
        var harmony = new Harmony(id);
        try
        {
            install(harmony);
            api.Logger.Notification("[Map Ground Storage Fix] {0} active; protecting {1}.", Mod.Info.Version, what);
            return true;
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(id);
            api.Logger.Error("[Map Ground Storage Fix] {0} not protected; patch installation failed: {1}", what, ex);
            return false;
        }
    }

    public override void Dispose()
    {
        new Harmony(MapColorGuard.HarmonyId).UnpatchAll(MapColorGuard.HarmonyId);
        new Harmony(ParticleGuard.HarmonyId).UnpatchAll(ParticleGuard.HarmonyId);
        MapColorGuard.Logger = ParticleGuard.Logger = null;
        mapActive = particlesActive = false;
        base.Dispose();
    }
}

using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace MapGroundStorageFix;

// The game ticks ground-storage particles on its "asyncparticles" thread, without a lock,
// while the main thread may be changing the same pile. An exception there closes the game.
public static class ParticleGuard
{
    public const string HarmonyId = "prospercraft.mapgroundstoragefix.particles";
    public static ILogger? Logger;
    private static long recovered;
    private static long nextWarning;
    public static long Recovered => Interlocked.Read(ref recovered);

    public static readonly MethodInfo Target = AccessTools.DeclaredMethod(typeof(BlockGroundStorage),
        nameof(BlockGroundStorage.OnAsyncClientParticleTick),
        [typeof(IAsyncParticleManager), typeof(BlockPos), typeof(float), typeof(float)])
        ?? throw new MissingMethodException("BlockGroundStorage.OnAsyncClientParticleTick");

    public static void Install(Harmony harmony) => harmony.Patch(Target,
        finalizer: new HarmonyMethod(typeof(ParticleGuard), nameof(Finish)));

    // Only the failures an unsynchronised read of a pile can cause. Anything else still surfaces.
    public static bool IsPileReadFailure(Exception ex) => ex is NullReferenceException
        or IndexOutOfRangeException or ArgumentOutOfRangeException or InvalidOperationException;

    // Returning null drops this one particle tick; the game tries the pile again on the next one.
    public static Exception? Finish(Exception? __exception, IAsyncParticleManager manager, BlockPos pos)
    {
        if (__exception == null || !IsPileReadFailure(__exception)) return __exception;
        Report(manager, pos, __exception);
        return null;
    }

    private static void Report(IAsyncParticleManager manager, BlockPos pos, Exception exception)
    {
        long count = Interlocked.Increment(ref recovered);
        long now = Environment.TickCount64;
        long due = Interlocked.Read(ref nextWarning);
        if (now < due || Interlocked.CompareExchange(ref nextWarning, now + 30_000, due) != due) return;
        // Diagnostic failure must not turn a skipped effect into a crash.
        try
        {
            Logger?.Warning("[Map Ground Storage Fix] Skipped the particles of one ground pile; recovered={0}, position={1}, dimension={2}, pile now: {3}. {4}",
                count, pos, pos?.dimension, Describe(manager, pos), exception);
        }
        catch { }
    }

    // Reads the pile again to show which part is missing. It may have changed since the failure.
    public static string Describe(IAsyncParticleManager? manager, BlockPos? pos)
    {
        try
        {
            if (manager?.BlockAccess == null) return "no block access";
            var entity = manager.BlockAccess.GetBlockEntity(pos);
            if (entity is not BlockEntityGroundStorage pile) return entity == null ? "no block entity" : "block entity " + entity.GetType().FullName;
            if (pile.Inventory == null) return pile.GetType().FullName + ", no inventory";
            var slots = new List<string>();
            for (int i = 0; i < pile.Inventory.Count; i++)
            {
                var slot = pile.Inventory[i];
                slots.Add(slot == null ? "MISSING SLOT" : slot.Itemstack == null ? "empty"
                    : slot.Itemstack.Collectible?.Code?.ToString() ?? $"UNKNOWN {slot.Itemstack.Class} id {slot.Itemstack.Id}");
            }
            return $"{pile.GetType().FullName}, api {(pile.Api == null ? "MISSING" : "ok")}, layout {pile.StorageProps?.Layout.ToString() ?? "MISSING"}, slots [{string.Join(", ", slots)}]";
        }
        catch (Exception ex) { return "unreadable (" + ex.GetType().Name + ")"; }
    }
}

using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace MapGroundStorageFix;

public static class MapColorGuard
{
    public const string HarmonyId = "prospercraft.mapgroundstoragefix";
    public const int FallbackColor = unchecked((int)0xff808080);
    public static ILogger? Logger;
    private static long recovered;
    private static long nextWarning;
    public static long Recovered => Interlocked.Read(ref recovered);

    public static readonly MethodInfo Target = AccessTools.Method(typeof(ChunkMapLayer), "GenerateChunkImage",
        [typeof(FastVec2i), typeof(IMapChunk), typeof(bool)])
        ?? throw new MissingMethodException("ChunkMapLayer.GenerateChunkImage");
    private static readonly MethodInfo ColorMethod = AccessTools.Method(typeof(Block), nameof(Block.GetColor),
        [typeof(ICoreClientAPI), typeof(BlockPos)]);
    private static readonly MethodInfo RandomMethod = AccessTools.Method(typeof(Block), nameof(Block.GetRandomColor),
        [typeof(ICoreClientAPI), typeof(BlockPos), typeof(BlockFacing), typeof(int)]);

    public static void Install(Harmony harmony) => harmony.Patch(Target,
        transpiler: new HarmonyMethod(typeof(MapColorGuard), nameof(Transpile)));

    // Only the map's two color calls are changed. Block methods and their existing
    // Harmony patches still run normally everywhere, including inside these wrappers.
    public static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.Select(instruction => new CodeInstruction(instruction)).ToList();
        int colors = 0, randoms = 0;
        foreach (var instruction in code)
        {
            if (instruction.Calls(ColorMethod))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(MapColorGuard), nameof(GetColor));
                colors++;
            }
            else if (instruction.Calls(RandomMethod))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(MapColorGuard), nameof(GetRandomColor));
                randoms++;
            }
        }
        if (colors != 1 || randoms != 1)
            throw new InvalidOperationException($"Unsupported map code: expected one of each color call, found {colors}/{randoms}.");
        return code;
    }

    public static int GetColor(Block block, ICoreClientAPI api, BlockPos pos)
    {
        try { return block.GetColor(api, pos); }
        catch (NullReferenceException ex) when (block is BlockGroundStorage)
        {
            Report(block, pos, "GetColor", ex);
            return FallbackColor;
        }
    }

    public static int GetRandomColor(Block block, ICoreClientAPI api, BlockPos pos, BlockFacing facing, int index)
    {
        try { return block.GetRandomColor(api, pos, facing, index); }
        catch (NullReferenceException ex) when (block is BlockGroundStorage)
        {
            Report(block, pos, "GetRandomColor", ex);
            return FallbackColor;
        }
    }

    private static void Report(Block block, BlockPos pos, string operation, Exception exception)
    {
        long count = Interlocked.Increment(ref recovered);
        long now = Environment.TickCount64;
        long due = Interlocked.Read(ref nextWarning);
        if (now < due || Interlocked.CompareExchange(ref nextWarning, now + 30_000, due) != due) return;
        // Diagnostic failure must not turn a recovered map lookup into a crash.
        try
        {
            Logger?.Warning("[Map Ground Storage Fix] Gray map color used; recovered={0}, operation={1}, block={2}, position={3}, dimension={4}. {5}",
                count, operation, block.Code?.ToString() ?? "unknown", pos, pos?.dimension, exception);
        }
        catch { }
    }
}

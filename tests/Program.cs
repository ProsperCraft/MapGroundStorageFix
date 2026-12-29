using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using MapGroundStorageFix;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

string game = Environment.GetEnvironmentVariable("VINTAGE_STORY")!;
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    foreach (string folder in new[] { game, Path.Combine(game, "Lib"), Path.Combine(game, "Mods") })
    {
        string path = Path.Combine(folder, name.Name + ".dll");
        if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
    }
    return null;
};
Run();

static void Run()
{
    int checks = 0;
    void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
    void Throws<T>(Action action, string message) where T : Exception
    {
        try { action(); } catch (T) { checks++; return; }
        throw new Exception(message);
    }

    var pos = new BlockPos(12, 34, 56);
    var ground = new BlockGroundStorage();
    var entity = new BlockEntityGroundStorage();
    var inventory = new InventoryGeneric(1, "map-test", null);
    inventory[0].Itemstack = new ItemStack { StackSize = 1 }; // Nonempty but unresolved collectible.
    AccessTools.Field(typeof(BlockEntityGroundStorage), "inventory").SetValue(entity, inventory);
    var accessor = Proxy.Make<IBlockAccessor>((method, _) => method.Name == "GetBlockEntity" ? entity : null);
    var world = Proxy.Make<IClientWorldAccessor>((method, _) => method.Name switch
    {
        "get_BlockAccessor" => accessor,
        "get_Rand" => new Random(1),
        _ => null
    });
    var api = Proxy.Make<ICoreClientAPI>((method, _) => method.Name == "get_World" ? world : null);

    Throws<NullReferenceException>(() => ground.GetColorWithoutTint(api, pos), "Real ground-storage method must reproduce missing-collectible NRE");
    Throws<NullReferenceException>(() => ground.GetColor(api, pos), "Real Block.GetColor must reach the crash");
    Throws<NullReferenceException>(() => ground.GetRandomColor(api, pos, BlockFacing.UP, 7), "Real random color must reproduce the same missing-collectible NRE");
    Check(MapColorGuard.GetColor(ground, api, pos) == MapColorGuard.FallbackColor, "Color failure should use gray");
    Check(MapColorGuard.GetRandomColor(ground, api, pos, BlockFacing.UP, 7) == MapColorGuard.FallbackColor, "Random color failure should use gray");
    Check(MapColorGuard.Recovered == 2, "Both failures should be counted");

    inventory[0].Itemstack = new ItemStack(new ColorItem(), 1);
    int good = ground.GetColor(api, pos);
    Check(MapColorGuard.GetColor(ground, api, pos) == good, "Healthy ground-storage color should retain original result");
    Check(MapColorGuard.GetRandomColor(ground, api, pos, BlockFacing.UP, 7) == ground.GetRandomColor(api, pos, BlockFacing.UP, 7), "Healthy random color should retain original result");
    Check(MapColorGuard.Recovered == 2, "Healthy calls must not increment recovery count");

    Throws<NullReferenceException>(() => MapColorGuard.GetColor(new BrokenBlock(), api, pos), "Other blocks' errors must propagate");
    Throws<NullReferenceException>(() => MapColorGuard.GetRandomColor(new BrokenBlock(), api, pos, BlockFacing.UP, 7), "Other blocks' random-color errors must propagate");
    Throws<InvalidOperationException>(() => MapColorGuard.GetColor(new OtherErrorGround(), api, pos), "Other exception types must propagate");
    Throws<InvalidOperationException>(() => MapColorGuard.GetRandomColor(new OtherErrorGround(), api, pos, BlockFacing.UP, 7), "Other random exception types must propagate");

    var harmony = new Harmony(MapColorGuard.HarmonyId + ".tests");
    MapColorGuard.Install(harmony);
    var current = PatchProcessor.GetCurrentInstructions(MapColorGuard.Target);
    Check(current.Count(i => i.Calls(AccessTools.Method(typeof(MapColorGuard), nameof(MapColorGuard.GetColor)))) == 1, "Installed game map must call safe color exactly once");
    Check(current.Count(i => i.Calls(AccessTools.Method(typeof(MapColorGuard), nameof(MapColorGuard.GetRandomColor)))) == 1, "Installed game map must call safe random color exactly once");

    // Executes both rewritten calls through real Harmony interception, without a GPU/world map.
    var fixture = AccessTools.Method(typeof(MapFixture), nameof(MapFixture.Render));
    inventory[0].Itemstack = new ItemStack { StackSize = 1 };
    Throws<NullReferenceException>(() => MapFixture.Render(ground, api, pos), "Fixture baseline must reproduce crash");
    harmony.Patch(fixture, transpiler: new HarmonyMethod(typeof(MapColorGuard), nameof(MapColorGuard.Transpile)));
    Check(MapFixture.Render(ground, api, pos) == (MapColorGuard.FallbackColor, MapColorGuard.FallbackColor), "Patched map calls must continue through both failures");
    Check(MapColorGuard.Recovered == 4, "Interception should count both recoveries");
    inventory[0].Itemstack = new ItemStack(new ColorItem(), 1);
    Check(MapFixture.Render(ground, api, pos) == (good, ground.GetRandomColor(api, pos, BlockFacing.UP, 7)), "Patched map must preserve usable colors");

    // A bad map signature fails installation instead of silently claiming protection.
    Throws<InvalidOperationException>(() => MapColorGuard.Transpile([]).ToList(), "Missing color calls must reject installation");
    var duplicate = PatchProcessor.GetCurrentInstructions(fixture, 0);
    Throws<InvalidOperationException>(() => MapColorGuard.Transpile(duplicate.Concat(duplicate)).ToList(), "Duplicate color calls must reject installation");
    harmony.UnpatchAll(harmony.Id);
    inventory[0].Itemstack = new ItemStack { StackSize = 1 };
    Throws<NullReferenceException>(() => MapFixture.Render(ground, api, pos), "Unpatching must restore original failure");
    Throws<NullReferenceException>(() => ground.GetColor(api, pos), "Direct block calls must remain unchanged");
    Check(Harmony.GetPatchInfo(MapColorGuard.Target)?.Owners.Contains(harmony.Id) != true, "Map patch must be removed on disposal");
    checks += ParticleTests.Run();
    Console.WriteLine($"{checks} checks passed against installed game assemblies.");
}

public class Proxy : DispatchProxy
{
    public System.Func<MethodInfo, object?[]?, object?> Handler = null!;
    public static T Make<T>(System.Func<MethodInfo, object?[]?, object?> handler) where T : class
    {
        T proxy = Create<T, Proxy>();
        ((Proxy)(object)proxy).Handler = handler;
        return proxy;
    }
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args);
}

sealed class ColorItem : Item
{
    public override int GetRandomColor(ICoreClientAPI api, ItemStack stack) => unchecked((int)0xff123456);
}
sealed class BrokenBlock : Block
{
    public override int GetColorWithoutTint(ICoreClientAPI api, BlockPos pos) => throw new NullReferenceException("unrelated");
    public override int GetRandomColor(ICoreClientAPI api, BlockPos pos, BlockFacing facing, int index = -1) => throw new NullReferenceException("unrelated");
}
sealed class OtherErrorGround : BlockGroundStorage
{
    public override int GetColorWithoutTint(ICoreClientAPI api, BlockPos pos) => throw new InvalidOperationException("unrelated");
    public override int GetRandomColor(ICoreClientAPI api, BlockPos pos, BlockFacing facing, int index = -1) => throw new InvalidOperationException("unrelated");
}
static class MapFixture
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static (int, int) Render(Block block, ICoreClientAPI api, BlockPos pos) =>
        (block.GetColor(api, pos), block.GetRandomColor(api, pos, BlockFacing.UP, 7));
}

using HarmonyLib;
using MapGroundStorageFix;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

// Runs the game's real BlockGroundStorage.OnAsyncClientParticleTick, before and after the guard.
static class ParticleTests
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
        Exception? Caught(Action action) { try { action(); return null; } catch (Exception ex) { return ex; } }

        var pos = new BlockPos(12, 34, 56);
        var ground = new BlockGroundStorage();
        AccessTools.Field(typeof(Block), "ParticleProperties")?.SetValue(ground, null);
        BlockEntity? entity = null;
        Exception? lookupError = null;
        var accessor = Proxy.Make<IBlockAccessor>((method, _) =>
            method.Name != "GetBlockEntity" ? null : lookupError != null ? throw lookupError : entity);
        var world = Proxy.Make<IClientWorldAccessor>((_, _) => null);
        var api = Proxy.Make<ICoreClientAPI>((method, _) => method.Name == "get_World" ? world : null);
        var manager = Proxy.Make<IAsyncParticleManager>((method, _) => method.Name == "get_BlockAccess" ? accessor : null);
        var emitter = new Emitter();

        BlockEntityGroundStorage Pile()
        {
            var pile = new BlockEntityGroundStorage { Api = api };
            AccessTools.PropertySetter(typeof(BlockEntityGroundStorage), "StorageProps")
                .Invoke(pile, [new GroundStorageProperties { Layout = EnumGroundStorageLayout.Quadrants }]);
            pile.Inventory[0].Itemstack = new ItemStack(emitter, 1);
            return pile;
        }
        ItemSlot[] Slots(BlockEntityGroundStorage pile) =>
            (ItemSlot[])AccessTools.Field(typeof(InventoryGeneric), "slots").GetValue(pile.Inventory)!;
        void Tick() => ground.OnAsyncClientParticleTick(manager, pos, 0f, 1f);

        // Ways a half-changed pile can look to the particle thread.
        var broken = new (string Name, BlockEntity Entity)[]
        {
            ("no inventory", With(Pile(), p => AccessTools.Field(typeof(BlockEntityGroundStorage), "inventory").SetValue(p, null))),
            ("missing slot", With(Pile(), p => Slots(p)[0] = null!)),
            ("unknown item", With(Pile(), p => p.Inventory[0].Itemstack = new ItemStack { StackSize = 1 })),
            ("not initialized", With(Pile(), p => p.Api = null)),
        };

        entity = Pile();
        Check(Caught(Tick) == null && emitter.Spawned == 1, "Healthy pile must spawn its particles in the original game");
        foreach (var (name, e) in broken)
        {
            entity = e;
            Check(Caught(Tick) is NullReferenceException, "Original game must crash on: " + name);
        }

        var harmony = new Harmony(ParticleGuard.HarmonyId + ".tests");
        ParticleGuard.Install(harmony);
        long before = ParticleGuard.Recovered;
        foreach (var (name, e) in broken)
        {
            entity = e;
            Check(Caught(Tick) == null, "Guard must keep the game running on: " + name);
        }
        Check(ParticleGuard.Recovered - before == broken.Length, "Every skipped tick must be counted");

        entity = Pile();
        Check(Caught(Tick) == null && emitter.Spawned == 2, "Healthy pile must still spawn its particles");
        entity = null;
        Check(Caught(Tick) == null, "A removed pile is not an error");
        Check(ParticleGuard.Recovered - before == broken.Length, "Healthy and removed piles must not be counted");

        entity = Pile();
        foreach (var ex in new Exception[] { new IndexOutOfRangeException(), new ArgumentOutOfRangeException(), new InvalidOperationException() })
        {
            lookupError = ex;
            Check(Caught(Tick) == null, "Guard must cover " + ex.GetType().Name);
        }
        lookupError = new NotSupportedException("unrelated");
        Check(Caught(Tick) is NotSupportedException, "Unrelated errors must still surface");
        lookupError = null;

        Check(ParticleGuard.Describe(manager, pos).Contains("slots [test:emitter, empty"), "Description of a healthy pile: " + ParticleGuard.Describe(manager, pos));
        foreach (var (e, text) in broken.Zip(["no inventory", "MISSING SLOT", "UNKNOWN", "api MISSING"]))
        {
            entity = e.Entity;
            Check(ParticleGuard.Describe(manager, pos).Contains(text), $"Description must name the fault '{text}'");
        }
        Check(ParticleGuard.Describe(null, pos) == "no block access", "Description must survive a missing manager");

        harmony.UnpatchAll(harmony.Id);
        entity = broken[0].Entity;
        Check(Caught(Tick) is NullReferenceException, "Unpatching must restore the original behavior");
        return checks;
    }

    static T With<T>(T value, Action<T> change) { change(value); return value; }
}

sealed class Emitter : Item, IGroundStoredParticleEmitter
{
    public int Spawned;
    public Emitter() => Code = new AssetLocation("test", "emitter");
    public bool ShouldSpawnGSParticles(IWorldAccessor world, ItemStack stack) => true;
    public void DoSpawnGSParticles(IAsyncParticleManager manager, BlockPos pos, Vec3f offset) => Spawned++;
}

using System.Collections;
using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Xunit;

/// <summary>Trampled ground at outlaw camps (roadmap 2.144): where it is painted, how long it stays and that it is given back.</summary>
[Collection("settings")]
public sealed class CampGroundWorldTests : IDisposable
{
    readonly (bool Camps, bool Ground) old = (LwMod.Settings.OutlawCamps, LwMod.Settings.OutlawCampGround);
    public CampGroundWorldTests() => (LwMod.Settings.OutlawCamps, LwMod.Settings.OutlawCampGround) = (true, true);
    public void Dispose() => (LwMod.Settings.OutlawCamps, LwMod.Settings.OutlawCampGround) = old;

    const float Near = 20000;                    // 2 km from the squad: out of sight, soon to be seen

    sealed class Fixture : IDisposable
    {
        public readonly World World;
        public readonly OutlawCampsSystem Camps;
        public readonly LwSystem State;
        public readonly CharacterId Leaf;

        public Fixture(MemoryStream? saved = null)
        {
            var data = HuntersWorldTests.Data();
            State = new LwSystem(null, null, data);
            // no population system: the camps stay where the test puts them
            Camps = new OutlawCampsSystem([new(8, "Kestrel", "kestrel", "camp", [])], null, data) { GroundUnder = (_, _) => 0x00000060u };
            World = W.World(State, Camps, new Meitou.Simulation.Player.PlayerSystem(data));
            World.GameHours = 200;
            Leaf = W.Spawn(World, "Leaf", W.Player, new Vector3(0, 150, 0));
            if (saved is not null) { saved.Position = 0; State.Read(saved); }
            World.RunTicks(2);
        }

        public void CampAt(float x, float z)
        {
            using var save = new MemoryStream();
            using (var w = new BinaryWriter(save, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                w.Write(3); w.Write(1);
                w.Write(8); w.Write(x); w.Write(z); w.Write(1L); w.Write(0);
                w.Write(0); w.Write(0); w.Write(0);
            }
            save.Position = 0;
            Camps.Read(save);
        }

        public void NoCamp()
        {
            using var save = new MemoryStream(new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
            Camps.Read(save);
        }

        public void Look((float X, float Z)? arriving = null)
        {
            Camps.TreadGround(World, Pursuit.Players(World), arriving);
            World.RunTicks(2);
        }

        /// <summary>The patches in force, by the engine's own account.</summary>
        public List<string> Bare()
        {
            object maps = typeof(World).GetProperty("Maps")!.GetValue(World)!;
            object patches = maps.GetType().GetProperty("Patches")!.GetValue(maps)!;
            object paint = patches.GetType().GetProperty("Paint")!.GetValue(patches)!;
            return [.. ((IEnumerable)paint.GetType().GetProperty("All")!.GetValue(paint)!).Cast<object>().Select(p => (string)p.GetType().GetProperty("Id")!.GetValue(p)!)];
        }

        /// <summary>What the patches in force say of a pixel; null where none applies.</summary>
        public uint? Pixel(int column, int row)
        {
            object maps = typeof(World).GetProperty("Maps")!.GetValue(World)!;
            object patches = maps.GetType().GetProperty("Patches")!.GetValue(maps)!;
            object paint = patches.GetType().GetProperty("Paint")!.GetValue(patches)!;
            object?[] ask = [column, row, null];
            return paint.GetType().GetMethod("TryGet")!.Invoke(paint, ask) is true ? (uint)ask[2]! : null;
        }

        public void Dispose() => World.Dispose();
    }

    static string Id(float x, float z) => "LivingWastelandMeitou/camp " + GroundRules.Pack(x, z);

    [SkippableFact]
    public void A_camp_near_the_squad_is_bare_and_stays_so_for_three_days_after_it_moves()
    {
        Skip.IfNot(OutlawCampsSystem.GroundAvailable, "this Meitou has no map patches");
        using var f = new Fixture();
        f.CampAt(Near, 0);
        f.Look();
        Assert.Equal([Id(Near, 0)], f.Bare());
        f.CampAt(0, Near);
        f.Look();
        Assert.Equal(new[] { Id(Near, 0), Id(0, Near) }.Order(), f.Bare().Order());
        f.World.GameHours += 71;
        f.Look();
        Assert.Equal(2, f.Bare().Count);
        f.World.GameHours += 2;
        f.Look();
        Assert.Equal([Id(0, Near)], f.Bare());
    }

    [SkippableTheory]
    [InlineData(5000)]           // in sight
    [InlineData(60000)]          // nobody will see it
    public void Nothing_is_painted_in_sight_or_far_away(float x)
    {
        Skip.IfNot(OutlawCampsSystem.GroundAvailable, "this Meitou has no map patches");
        using var f = new Fixture();
        f.CampAt(x, 0);
        f.Look();
        Assert.Empty(f.Bare());
    }

    [SkippableFact]
    public void Ground_in_sight_keeps_its_look_until_the_squad_has_gone()
    {
        Skip.IfNot(OutlawCampsSystem.GroundAvailable, "this Meitou has no map patches");
        using var f = new Fixture();
        f.CampAt(Near, 0);
        f.Look();
        f.CampAt(90000, 0);
        f.Look();
        Meitou.Simulation.DebugTeleport to(float x) => new([f.Leaf], new Vector3(x, 150, 0)) { Tick = f.World.Tick };
        f.World.Commands.Enqueue(to(Near));
        f.World.RunTicks(3);
        f.World.GameHours += 100;
        f.Look();
        Assert.Equal([Id(Near, 0)], f.Bare());
        f.World.Commands.Enqueue(to(0));
        f.World.RunTicks(3);
        f.Look();
        Assert.Empty(f.Bare());
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Turning_it_or_the_camps_off_gives_every_spot_back(bool camps)
    {
        Skip.IfNot(OutlawCampsSystem.GroundAvailable, "this Meitou has no map patches");
        using var f = new Fixture();
        f.CampAt(Near, 0);
        f.Look();
        if (camps) LwMod.Settings.OutlawCamps = false; else LwMod.Settings.OutlawCampGround = false;
        f.Look();
        Assert.Empty(f.Bare());
    }

    [SkippableFact]
    public void An_old_camp_is_remembered_through_a_save()
    {
        Skip.IfNot(OutlawCampsSystem.GroundAvailable, "this Meitou has no map patches");
        using var save = new MemoryStream();
        using (var f = new Fixture())
        {
            f.CampAt(Near, 0);
            f.Look();
            f.NoCamp();                          // wiped out
            f.Look();
            f.State.Write(save);
        }
        using var loaded = new Fixture(save);
        loaded.NoCamp();
        loaded.Look();
        Assert.Equal([Id(Near, 0)], loaded.Bare());
    }

    [SkippableFact]
    public void The_squad_put_down_at_a_camp_finds_its_ground_bare()
    {
        Skip.IfNot(OutlawCampsSystem.GroundAvailable, "this Meitou has no map patches");
        using var f = new Fixture();
        f.CampAt(60000, 0);
        f.Look(arriving: (60000, 0));
        Assert.Equal([Id(60000, 0)], f.Bare());
    }

    [SkippableFact]
    public void Ground_that_cannot_be_read_is_left_alone()
    {
        Skip.IfNot(OutlawCampsSystem.GroundAvailable, "this Meitou has no map patches");
        using var f = new Fixture();
        f.Camps.GroundUnder = null;              // no game files here
        f.CampAt(Near, 0);
        f.Look();
        f.Look();
        Assert.Empty(f.Bare());
    }

    /// <summary>A Kenshi folder with one ground tile, its road along column 5000: read as Meitou reads the real one.</summary>
    [SkippableFact]
    public void The_games_own_ground_files_are_read_and_a_road_through_the_camp_stays()
    {
        Skip.IfNot(OutlawCampsSystem.GroundAvailable, "this Meitou has no map patches");
        Skip.IfNot(File.Exists(Path.Combine(AppContext.BaseDirectory, "StbImageSharp.dll")), "Meitou's image library is not in this folder of its files");
        string root = Directory.CreateTempSubdirectory("twr-ground").FullName;
        string? was = Environment.GetEnvironmentVariable("KENSHI_PATH");
        try
        {
            string land = Path.Combine(root, "data", "newland", "land", "overlaymaps");
            Directory.CreateDirectory(land);
            File.WriteAllBytes(Path.Combine(root, "data", "gamedata.base"), []);
            // columns 4096 to 5119, rows 3072 to 4095
            File.WriteAllBytes(Path.Combine(land, "new_overlay.4.3.png"), Png((x, _) => x + 4096 == 5000 ? [0, 0, 0, 255] : [200, 0, 0, 0]));
            Environment.SetEnvironmentVariable("KENSHI_PATH", root);

            using var f = new Fixture();
            f.Camps.GroundUnder = null;
            var (x, z) = GroundRules.Middle(4000 * GroundRules.Grid + 5000 + 1);
            var beside = (X: x + 72, Z: z);                        // two pixels off the road
            f.World.Commands.Enqueue(new DebugTeleport([f.Leaf], new Vector3(x - Near, 150, z)) { Tick = f.World.Tick });
            f.World.RunTicks(3);
            f.CampAt(beside.X, beside.Z);
            f.Look();                                              // asks for the file
            f.Look();
            Assert.Equal([Id(beside.X, beside.Z)], f.Bare());
            Assert.Null(f.Pixel(5000, 4000));
            Assert.Equal(150u | 235u << 16, f.Pixel(5002, 4000));
        }
        finally
        {
            Environment.SetEnvironmentVariable("KENSHI_PATH", was);
            Directory.Delete(root, recursive: true);
        }
    }

    static byte[] Png(Func<int, int, byte[]> pixel)
    {
        const int side = 1024;
        var raw = new MemoryStream();
        using (var zip = new System.IO.Compression.ZLibStream(raw, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            for (int y = 0; y < side; y++)
            {
                zip.WriteByte(0);
                for (int x = 0; x < side; x++) zip.Write(pixel(x, y));
            }
        var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk("IHDR", [0, 0, 4, 0, 0, 0, 4, 0, 8, 6, 0, 0, 0]);
        Chunk("IDAT", raw.ToArray());
        Chunk("IEND", []);
        return png.ToArray();

        void Chunk(string kind, byte[] body)
        {
            byte[] all = [.. System.Text.Encoding.ASCII.GetBytes(kind), .. body];
            uint crc = 0xFFFFFFFF;
            foreach (byte b in all)
            {
                crc ^= b;
                for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
            }
            Span<byte> number = stackalloc byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(number, body.Length);
            png.Write(number);
            png.Write(all);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
            png.Write(number);
        }
    }
}

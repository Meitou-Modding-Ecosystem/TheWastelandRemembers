// Jame's Fiefdom (1.0.3 and later): someone the player's town exiles for a crime. FiefdomApi.RegisterTownEventListener tells what happens in the
// player's towns; found by reflection, so this mod loads the same with Fiefdom or without it. Its listener is an interface this mod can't name
// at build time, so one is made at load, inside Fiefdom's own load context: each mod has its own, and a type made in ours could not find
// Fiefdom.dll. The type made there can't find this mod either, so it only calls a delegate it's given. Read in Fiefdom's source, 2026-12-26.
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

public static class FiefdomLink
{
    public const string AssemblyName = "Fiefdom", TypeName = "Fiefdom.FiefdomApi", Id = "the-wasteland-remembers";
    static readonly object gate = new();
    static int assembliesSeen = -1;
    static Assembly? attached;

    /// <summary>Listens to Fiefdom's towns, once it is loaded. Looks again only when another assembly has loaded since.</summary>
    internal static void Attach()
    {
        if (attached is not null) return;
        lock (gate)
        {
            var all = AppDomain.CurrentDomain.GetAssemblies();
            if (attached is not null || all.Length == assembliesSeen) return;
            assembliesSeen = all.Length;
            foreach (var a in all)
                if (a.GetName().Name == AssemblyName && Attach(a)) return;
        }
    }

    internal static bool Attach(Assembly fiefdom)
    {
        try
        {
            if (fiefdom.GetType(TypeName)?.GetMethod("RegisterTownEventListener") is not { IsStatic: true } register ||
                register.GetParameters() is not [{ ParameterType: var id }, { ParameterType: { IsInterface: true } listener }] || id != typeof(string) ||
                Build(listener) is not { } made) return false;
            var one = Activator.CreateInstance(made)!;
            made.GetField("To")!.SetValue(one, (Action<World, object>)Told);
            register.Invoke(null, [Id, one]);
            attached = fiefdom;
            LwMod.Log("Fiefdom: listening for exiles from the player's towns");
            return true;
        }
        catch (Exception e)
        {
            LwMod.Log($"Fiefdom: exiles can't come back with a grudge ({e.GetBaseException().Message})");
            return false;
        }
    }

    static Type? Build(Type listener)
    {
        if (listener.GetMethod("OnTownEvent") is not { } told || told.ReturnType != typeof(void) || listener.GetMethods().Length != 1 ||
            told.GetParameters() is not [{ ParameterType: var world }, { ParameterType: var second }] || world != typeof(World)) return null;
        var payload = second.IsByRef ? second.GetElementType()! : second;
        AssemblyBuilder home;
        using (AssemblyLoadContext.EnterContextualReflection(listener.Assembly))
            home = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("LivingWastelandFiefdom"), AssemblyBuilderAccess.Run);
        var type = home.DefineDynamicModule("Listener").DefineType("FiefdomListener", TypeAttributes.Public | TypeAttributes.Sealed, typeof(object), [listener]);
        type.DefineDefaultConstructor(MethodAttributes.Public);
        var to = type.DefineField("To", typeof(Action<World, object>), FieldAttributes.Public);
        var ps = told.GetParameters();
        var method = type.DefineMethod(told.Name, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig |
            MethodAttributes.NewSlot, CallingConventions.HasThis, typeof(void), null, null, ps.Select(p => p.ParameterType).ToArray(),
            ps.Select(p => p.GetRequiredCustomModifiers()).ToArray(), ps.Select(p => p.GetOptionalCustomModifiers()).ToArray());
        var il = method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, to);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldarg_2);
        if (second.IsByRef) il.Emit(OpCodes.Ldobj, payload);
        if (payload.IsValueType) il.Emit(OpCodes.Box, payload);
        il.Emit(OpCodes.Callvirt, typeof(Action<World, object>).GetMethod("Invoke")!);
        il.Emit(OpCodes.Ret);
        type.DefineMethodOverride(method, told);
        return type.CreateType();
    }

    static void Told(World world, object what)
    {
        try
        {
            var type = what.GetType();
            object? Of(string name) => type.GetProperty(name)?.GetValue(what);
            if (Of("Kind")?.ToString() != "CrimeSentenced" || Of("Detail") as string != "exiled" || Of("ActorLastingId") is not ulong who || who == 0) return;
            RivalsSystem.For(world)?.Exiled(world, who, Of("TownName") as string ?? "");
        }
        catch (Exception e) { LwMod.Log($"Fiefdom: an exile was missed ({e.GetBaseException().Message})"); }
    }
}

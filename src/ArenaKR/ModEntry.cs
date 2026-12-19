using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using TesArenaRemake.Foundation.Modding;

namespace ArenaKR
{
    /// <summary>Entry point loaded by Arena Rebuilt's mod host (mod.json entryType).</summary>
    public sealed class ModEntry : IArenaModV01
    {
        internal static IArenaModContextV01 Context;

        public void OnLoad(IArenaModContextV01 context)
        {
            Context = context;
            HarmonyLoader.Install();
            Apply();
        }

        public void OnUnload()
        {
            try { Remove(); } catch (Exception ex) { Log("unload failed: " + ex); }
            Context = null;
        }

        // Kept out of OnLoad so the JIT resolves 0Harmony only after the resolver is installed.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Apply()
        {
            try { KoreanPatches.Apply(); }
            catch (Exception ex) { Log("patch failed: " + ex); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Remove() => KoreanPatches.Remove();

        internal static void Log(string message)
        {
            string line = "[ArenaKR] " + message;
            try { Context?.Log(line); } catch { }
            UnityEngine.Debug.Log(line);
        }

        internal static byte[] ReadResource(string name)
        {
            using Stream s = typeof(ModEntry).Assembly.GetManifestResourceStream(name)
                ?? throw new FileNotFoundException("embedded resource missing: " + name);
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }

    /// <summary>The mod host loads only our assembly from bytes; supply the embedded 0Harmony on demand.</summary>
    internal static class HarmonyLoader
    {
        private const string Key = "ArenaKR.HarmonyResolverInstalled";

        public static void Install()
        {
            if (AppDomain.CurrentDomain.GetData(Key) != null)
            {
                return;
            }
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            AppDomain.CurrentDomain.SetData(Key, true);
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            if (!new AssemblyName(args.Name).Name.Equals("0Harmony", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (loaded.GetName().Name == "0Harmony")
                {
                    return loaded;
                }
            }
            return Assembly.Load(ModEntry.ReadResource("ArenaKR.0Harmony.dll"));
        }
    }
}

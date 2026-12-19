using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TesArenaRemake.Foundation.Modding;
using TesArenaRemake.UnityPrototype.GameStart;
using UnityEngine;

namespace ArenaKR
{
    internal static class KoreanPatches
    {
        private const string HarmonyId = "kr.arena-rebuilt.korean";
        private const string TranslationPrefix = "ko:";

        private static Harmony harmony;
        private static HangulFont hangul;
        private static Action<ArenaClassicLogicalCanvasV01, int, int, Color32> setLogicalPixel;
        private static readonly Dictionary<MethodBase, int> textArgIndex = new Dictionary<MethodBase, int>();
        private static readonly Dictionary<string, string> translationCache = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly HashSet<string> loggedFonts = new HashSet<string>();
        private static readonly HashSet<string> producedTranslations = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> loggedImages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Texture2D> imageCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        public static void Apply()
        {
            hangul = new HangulFont(ModEntry.ReadResource("ArenaKR.hangul.krfn"));
            translationCache.Clear();
            textArgIndex.Clear();
            imageCache.Clear();
            producedTranslations.Clear();
            Patterns.Load(LookupLiteral);
            Untranslated.Open();

            harmony = new Harmony(HarmonyId);
            harmony.UnpatchAll(HarmonyId); // a reload creates a fresh assembly; drop the previous instance's patches

            setLogicalPixel = AccessTools.MethodDelegate<Action<ArenaClassicLogicalCanvasV01, int, int, Color32>>(
                AccessTools.Method(typeof(ArenaClassicLogicalCanvasV01), "SetLogicalPixel"));

            Type font = typeof(ArenaClassicBitmapFontV01);
            harmony.Patch(AccessTools.Method(font, nameof(ArenaClassicBitmapFontV01.RasterWidth)),
                prefix: new HarmonyMethod(typeof(KoreanPatches), nameof(RasterWidthPrefix)));
            harmony.Patch(AccessTools.Method(font, nameof(ArenaClassicBitmapFontV01.Pixel)),
                prefix: new HarmonyMethod(typeof(KoreanPatches), nameof(PixelPrefix)));
            harmony.Patch(AccessTools.Method(typeof(ArenaClassicLogicalCanvasV01), "DrawGlyph"),
                prefix: new HarmonyMethod(typeof(KoreanPatches), nameof(DrawGlyphPrefix)));

            harmony.Patch(AccessTools.Method(typeof(ArenaHydratedGameStartAssetsV01), "LoadPngLocked"),
                prefix: new HarmonyMethod(typeof(KoreanPatches), nameof(LoadPngPrefix)));
            // In the on-demand store a PNG's file name is its content hash. Remember which route key each
            // artifact came from, so overrides can use the original image name (MENU, OUTPROV_002 ...).
            Type request = AccessTools.TypeByName("TesArenaRemake.Foundation.GameStart.ArenaDirectContentRequestV01");
            Type exact = AccessTools.TypeByName("TesArenaRemake.Foundation.GameStart.ArenaExactVisualContentProviderV01");
            if (request != null)
            {
                harmony.Patch(AccessTools.Method(request, "RequireAsset", new[] { typeof(string) }),
                    postfix: new HarmonyMethod(typeof(KoreanPatches), nameof(RequireAssetPostfix)));
            }
            if (exact != null)
            {
                harmony.Patch(AccessTools.Method(exact, "RequireUiSourceFrameWindow"),
                    postfix: new HarmonyMethod(typeof(KoreanPatches), nameof(RequireFrameWindowPostfix)));
            }

            // Translate every public canvas text entry point and the font measure helpers,
            // so layout code that measures before drawing sees the Korean width.
            var translate = new HarmonyMethod(typeof(KoreanPatches), nameof(TranslatePrefix));
            IEnumerable<MethodInfo> targets = typeof(ArenaClassicLogicalCanvasV01)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Concat(new[]
                {
                    AccessTools.Method(font, nameof(ArenaClassicBitmapFontV01.Measure)),
                    AccessTools.Method(font, nameof(ArenaClassicBitmapFontV01.MeasureSourceDraw)),
                    AccessTools.Method(font, nameof(ArenaClassicBitmapFontV01.MeasurePacked)),
                });
            int count = 0;
            foreach (MethodInfo m in targets)
            {
                ParameterInfo p = m.GetParameters().FirstOrDefault(x => x.Name == "text" && x.ParameterType == typeof(string));
                if (p == null)
                {
                    continue;
                }
                textArgIndex[m] = p.Position;
                harmony.Patch(m, prefix: translate);
                count++;
            }
            // Renderer helpers that split a whole message into lines before handing each line to the canvas:
            // the translation key is the whole message, so translate it here, before the split.
            Type renderer = typeof(ArenaClassicGameStartRendererV01);
            string[] splitters = { "DrawCenteredLines", "ComposeStatusPopUp", "SourceSizedMessageBounds",
                                   "CinematicSubtitleFits", "DrawServiceDetail", "DrawCenteredInRectangle" };
            foreach (MethodInfo m in renderer.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                                                         | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (Array.IndexOf(splitters, m.Name) < 0)
                {
                    continue;
                }
                ParameterInfo p = m.GetParameters().FirstOrDefault(x => (x.Name == "text" || x.Name == "detail")
                                                                         && x.ParameterType == typeof(string));
                if (p == null)
                {
                    continue;
                }
                textArgIndex[m] = p.Position;
                harmony.Patch(m, prefix: translate);
                count++;
            }
            // Menus prepared in advance (inventory / equipment, spellbook, paper doll) decode their PNG bytes
            // here instead of going through LoadPngLocked.
            Type uiResources = AccessTools.TypeByName("TesArenaRemake.UnityPrototype.GameStart.ArenaClassicUiResourcesV01");
            MethodInfo prepared = uiResources == null ? null : AccessTools.Method(uiResources, "DecodePreparedMenuFrame");
            if (prepared != null)
            {
                harmony.Patch(prepared, prefix: new HarmonyMethod(typeof(KoreanPatches), nameof(PreparedMenuPrefix)));
            }
            else
            {
                ModEntry.Log("DecodePreparedMenuFrame not found; prepared menu images stay English");
            }
            // Wrapped text advances font.LineHeight (Height + 1) per line, which is no taller than the Hangul
            // cell: with the drop shadow the lines touch. Korean text gets its own line step.
            Type canvasType = typeof(ArenaClassicLogicalCanvasV01);
            foreach (string wrapped in new[] { "DrawWrappedCentered", "DrawWrapped" })
            {
                MethodInfo m = AccessTools.Method(canvasType, wrapped);
                if (m != null)
                {
                    harmony.Patch(m, prefix: new HarmonyMethod(typeof(KoreanPatches), nameof(WrappedPrefix)) { priority = Priority.Low });
                }
            }
            // Inventory / loot lines: "*" or " " + item name + " x2" + " 581/600" + " Ch 3". Translate the name only.
            Type shell = AccessTools.TypeByName("TesArenaRemake.UnityPrototype.GameStart.ArenaGameStartShellV01");
            foreach (string lineMethod in new[] { "CanonicalItemLine", "SourceLootItemLine" })
            {
                MethodInfo m = shell == null ? null : AccessTools.Method(shell, lineMethod);
                if (m != null)
                {
                    harmony.Patch(m, postfix: new HarmonyMethod(typeof(KoreanPatches), nameof(ItemLinePostfix)));
                }
                else
                {
                    ModEntry.Log(lineMethod + " not found; inventory lines stay English");
                }
            }
            // Loading captions get animated dots appended before drawing; translate the caption first.
            Type loading = AccessTools.TypeByName("TesArenaRemake.UnityPrototype.GameStart.ArenaLoadingPresentationV01");
            MethodInfo loadingDraw = loading == null ? null : AccessTools.Method(loading, "Draw", new[] { typeof(string) });
            if (loadingDraw != null)
            {
                harmony.Patch(loadingDraw, prefix: new HarmonyMethod(typeof(KoreanPatches), nameof(CaptionPrefix)));
            }
            MethodInfo descPages = AccessTools.Method(renderer, "SourceDescriptiveTextPages");
            if (descPages != null)
            {
                harmony.Patch(descPages, prefix: new HarmonyMethod(typeof(KoreanPatches), nameof(DescriptivePagesPrefix)));
            }
            // Cinematic subtitles (Ria's vision, quest scenes, death text) are paged 60 characters x 3 lines from
            // the whole speech; page the Korean text by pixel width instead.
            MethodInfo pages = AccessTools.Method(renderer, "SourceCinematicSubtitlePages");
            if (pages != null)
            {
                harmony.Patch(pages, prefix: new HarmonyMethod(typeof(KoreanPatches), nameof(SubtitlePagesPrefix)));
                count++;
            }
            // The launcher shell also draws Unity IMGUI labels (GUI.Label / GUILayout.Label / GUI.Button with a
            // string); every such overload wraps the text with the internal GUIContent.Temp(string).
            Type guiContent = AccessTools.TypeByName("UnityEngine.GUIContent");
            MethodInfo temp = guiContent == null ? null : AccessTools.Method(guiContent, "Temp", new[] { typeof(string) });
            if (temp != null)
            {
                harmony.Patch(temp, prefix: new HarmonyMethod(typeof(KoreanPatches), nameof(FirstArgPrefix)));
                count++;
            }
            else
            {
                ModEntry.Log("GUIContent.Temp(string) not found; IMGUI labels stay English");
            }
            ConstructorInfo ctor = guiContent == null ? null : AccessTools.Constructor(guiContent, new[] { typeof(string) });
            if (ctor != null)
            {
                harmony.Patch(ctor, prefix: new HarmonyMethod(typeof(KoreanPatches), nameof(FirstArgPrefix)));
                count++;
            }
            ModEntry.Log($"patched font + {count} text entry points; Hangul tiers loaded");
        }

        public static void Remove()
        {
            harmony?.UnpatchAll(HarmonyId);
            harmony = null;
        }

        private static string Translate(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }
            if (translationCache.TryGetValue(text, out string cached))
            {
                return cached;
            }
            string result = Patterns.Matcher != null ? Patterns.Matcher.Translate(text) : LookupLiteral(text);
            if (result == null && text.IndexOf('\n') >= 0)
            {
                // Message logs and status boxes stack several messages, one per line: translate line by line.
                string[] parts = text.Split('\n');
                bool any = false;
                for (int i = 0; i < parts.Length; i++)
                {
                    string line = parts[i].TrimEnd('\r');
                    string t = line.Length == 0 ? null
                        : Patterns.Matcher != null ? Patterns.Matcher.Translate(line) : LookupLiteral(line);
                    if (t != null)
                    {
                        parts[i] = t;
                        any = true;
                    }
                    else if (line.Length > 0 && !HasHangul(line) && !producedTranslations.Contains(line))
                    {
                        Untranslated.Record(line);
                    }
                }
                if (any)
                {
                    result = string.Join("\n", parts);
                }
            }
            if (result == null)
            {
                result = text;
                if (!producedTranslations.Contains(text) && !HasHangul(text))
                {
                    Untranslated.Record(text);
                }
            }
            else
            {
                producedTranslations.Add(result);
            }
            if (translationCache.Count > 50000)
            {
                translationCache.Clear(); // dynamic strings (counters, timers) would otherwise grow without bound
            }
            translationCache[text] = result;
            return result;
        }

        private static string LookupLiteral(string text)
        {
            string ko = ArenaModRuntimeHostV01.Active.GetUiString(TranslationPrefix + text, null);
            return string.IsNullOrEmpty(ko) ? null : ko;
        }

        private static void PreparedMenuPrefix(string source, int index, ref byte[] png)
        {
            string name = index == 0 ? source.ToUpperInvariant() : source.ToUpperInvariant() + "_" + index.ToString("000");
            if (loggedImages.Add("menu:" + name))
            {
                ModEntry.Log($"menu image {name}");
            }
            if (ArenaModRuntimeHostV01.Active.TryGetAssetOverrideBytes(ArenaModDomainV01.Textures, name, out byte[] bytes, out _))
            {
                png = bytes;
            }
        }

        private static readonly System.Text.RegularExpressions.Regex ItemLineParts =
            new System.Text.RegularExpressions.Regex(@"^([* ]?)(.+?)((?: x\d+)?(?: \d+/\d+)?(?: Ch \d+)?(?: \(\d+\))?)$",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        private static void CaptionPrefix(ref string caption)
        {
            if (!string.IsNullOrEmpty(caption) && !HasHangul(caption))
            {
                caption = Translate(caption);
            }
        }

        private static void ItemLinePostfix(ref string __result)
        {
            if (string.IsNullOrEmpty(__result) || HasHangul(__result))
            {
                return;
            }
            var m = ItemLineParts.Match(__result);
            if (!m.Success)
            {
                return;
            }
            string name = m.Groups[2].Value;
            string ko = Translate(name);
            if (ko == name)
            {
                return;
            }
            string tail = m.Groups[3].Value.Replace(" Ch ", " 충전 ");
            __result = m.Groups[1].Value + ko + tail;
            producedTranslations.Add(__result);
        }

        /// <summary>Line step for Korean text: the Hangul cell plus the shadow row plus one blank row.</summary>
        internal static int KoreanLineStep(ArenaClassicBitmapFontV01 font, bool shadow)
        {
            int step = font.LineHeight;
            if (hangul != null && hangul.TryGet(font.Height, '\uAC00', out HangulFont.Tier t, out _))
            {
                step = Math.Max(step, t.CellHeight + (shadow ? 2 : 1));
            }
            return step;
        }

        private static bool WrappedPrefix(ArenaClassicLogicalCanvasV01 __instance, MethodBase __originalMethod,
                                          ArenaClassicBitmapFontV01 font, string text, RectInt bounds, Color32 color, bool shadow)
        {
            if (string.IsNullOrEmpty(text) || !HasHangul(text))
            {
                return true;
            }
            int step = KoreanLineStep(font, shadow);
            if (step <= font.LineHeight)
            {
                return true;
            }
            if (!ArenaClassicLogicalCanvasV01.IsRenderEvent)
            {
                return false;
            }
            bool centered = __originalMethod.Name == "DrawWrappedCentered";
            int y = bounds.y;
            foreach (string line in __instance.WrappedLines(font, text, bounds.width))
            {
                if (centered)
                {
                    __instance.DrawCenteredText(font, line, bounds.x + bounds.width / 2, y, color, shadow);
                }
                else
                {
                    __instance.DrawText(font, line, bounds.x, y, color, shadow);
                }
                y += step;
                if (y + font.Height > bounds.yMax)
                {
                    break;
                }
            }
            return false;
        }

        /// <summary>Dungeon descriptions are paged by the box height; page Korean with the wider line step.</summary>
        private static bool DescriptivePagesPrefix(ArenaClassicGameStartRendererV01 __instance, ref string text,
                                                   ref IReadOnlyList<string> __result)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return true;
            }
            string ko = Translate(text);
            if (!HasHangul(ko))
            {
                return true;
            }
            ArenaClassicBitmapFontV01 font = __instance.Compositor.Font("TEENYFNT");
            RectInt box = ArenaClassicGameStartRendererV01.DescriptiveViewportTextRectangle;
            IReadOnlyList<string> lines = __instance.Compositor.Canvas.WrappedLines(font, ko, box.width);
            int perPage = Math.Max(1, (box.height - font.Height) / KoreanLineStep(font, true) + 1);
            var list = new List<string>();
            for (int i = 0; i < lines.Count; i += perPage)
            {
                list.Add(string.Join("\n", lines.Skip(i).Take(perPage)));
            }
            if (list.Count == 0)
            {
                list.Add("");
            }
            __result = list;
            return false;
        }

        private static bool SubtitlePagesPrefix(ArenaClassicGameStartRendererV01 __instance, ref string text,
                                                ref IReadOnlyList<string> __result)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return true;
            }
            string flat = string.Join(" ", text.Replace("\r", " ").Replace("\n", " ")
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            string ko = Translate(flat);
            if (ko == flat)
            {
                ko = Translate(text);
            }
            if (!HasHangul(ko))
            {
                return true;
            }
            ArenaClassicBitmapFontV01 font = __instance.Compositor.Font("ARENAFNT");
            int width = ArenaClassicGameStartRendererV01.CinematicSubtitleRectangle.width - 8;
            var lines = new List<string>();
            string line = "";
            foreach (string word in ko.Replace("\r", " ").Replace("\n", " ")
                         .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string cand = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && font.MeasureSourceDraw(cand) > width)
                {
                    lines.Add(line);
                    line = word;
                }
                else
                {
                    line = cand;
                }
            }
            if (line.Length > 0)
            {
                lines.Add(line);
            }
            var result = new List<string>();
            for (int i = 0; i < lines.Count; i += 3)
            {
                result.Add(string.Join("\n", lines.Skip(i).Take(3)));
            }
            __result = result;
            return false;
        }

        internal static bool HasHangul(string s)
        {
            if (s == null)
            {
                return false;
            }
            foreach (char c in s)
            {
                if (c >= '\uAC00' && c <= '\uD7A3')
                {
                    return true;
                }
            }
            return false;
        }

        private static void TranslatePrefix(MethodBase __originalMethod, object[] __args)
        {
            if (textArgIndex.TryGetValue(__originalMethod, out int i) && __args[i] is string s)
            {
                __args[i] = Translate(s);
            }
        }

        private static void FirstArgPrefix(object[] __args)
        {
            if (__args.Length > 0 && __args[0] is string s)
            {
                __args[0] = Translate(s);
            }
        }

        private static bool RasterWidthPrefix(ArenaClassicBitmapFontV01 __instance, char character, ref int __result)
        {
            if (loggedFonts.Add(__instance.SourceId))
            {
                ModEntry.Log($"font {__instance.SourceId} height={__instance.Height}");
            }
            if (!HangulFont.IsKorean(character) || !hangul.TryGet(__instance.Height, character, out _, out HangulFont.Glyph g))
            {
                return true;
            }
            __result = g.Width;
            return false;
        }

        /// <summary>Other callers sample Pixel() inside the Arena font's own height: bottom-align the Hangul cell.</summary>
        private static bool PixelPrefix(ArenaClassicBitmapFontV01 __instance, char character, int x, int y, ref bool __result)
        {
            if (!HangulFont.IsKorean(character) || !hangul.TryGet(__instance.Height, character, out HangulFont.Tier t, out HangulFont.Glyph g))
            {
                return true;
            }
            int row = y - VerticalOffset(__instance.Height, t.CellHeight);
            __result = x >= 0 && x < g.Width && row >= 0 && row < t.CellHeight && (g.Rows[row] & (0x8000 >> x)) != 0;
            return false;
        }

        /// <summary>The canvas draws Hangul at its full cell height, which may extend above a small Arena font.</summary>
        private static bool DrawGlyphPrefix(ArenaClassicLogicalCanvasV01 __instance, ArenaClassicBitmapFontV01 font, char character, int x, int y, Color32 color)
        {
            if (!HangulFont.IsKorean(character) || !hangul.TryGet(font.Height, character, out HangulFont.Tier t, out HangulFont.Glyph g))
            {
                return true;
            }
            int top = y + VerticalOffset(font.Height, t.CellHeight);
            for (int row = 0; row < t.CellHeight; row++)
            {
                ushort bits = g.Rows[row];
                if (bits == 0)
                {
                    continue;
                }
                for (int col = 0; col < g.Width; col++)
                {
                    if ((bits & (0x8000 >> col)) != 0)
                    {
                        setLogicalPixel(__instance, x + col, top + row, color);
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Every classic UI PNG passes through LoadPngLocked(path). Swap in assets/textures/&lt;same name&gt;.png
        /// from the mod package (host keeps any texture key, not only HUD_PORTRAIT) and log each name once
        /// so translators know which images exist.
        /// </summary>
        private static readonly Dictionary<string, string> artifactKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static void Remember(object result)
        {
            if (result == null)
            {
                return;
            }
            string key = Traverse.Create(result).Property("RequestKey").GetValue<string>();
            string artifact = Traverse.Create(result).Property("ArtifactPath").GetValue<string>();
            if (!string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(artifact))
            {
                lock (artifactKeys)
                {
                    artifactKeys[artifact] = key;
                }
            }
        }

        private static void RequireAssetPostfix(object __result) => Remember(__result);

        private static void RequireFrameWindowPostfix(System.Collections.IEnumerable __result)
        {
            if (__result == null)
            {
                return;
            }
            foreach (object item in __result)
            {
                Remember(item);
            }
        }

        /// <summary>MENU__texture-v2-3b37.. -> MENU; OUTPROV__texture-..__frame_002 -> OUTPROV_002.</summary>
        internal static string OverrideName(string keyOrPath)
        {
            string leaf = System.IO.Path.GetFileNameWithoutExtension(keyOrPath);
            int cut = leaf.IndexOf("__", StringComparison.Ordinal);
            if (cut < 0)
            {
                return leaf;
            }
            string name = leaf.Substring(0, cut);
            int frame = leaf.LastIndexOf("__frame_", StringComparison.Ordinal);
            return frame >= 0 ? name + "_" + leaf.Substring(frame + 8) : name;
        }

        private static bool LoadPngPrefix(string path, ref Texture2D __result)
        {
            string key;
            lock (artifactKeys)
            {
                artifactKeys.TryGetValue(path, out key);
            }
            string name = OverrideName(key ?? path);
            if (loggedImages.Add(name))
            {
                ModEntry.Log($"ui image {name} <- {path}");
            }
            if (imageCache.TryGetValue(name, out Texture2D cached) && cached != null)
            {
                __result = cached;
                return false;
            }
            if (!ArenaModRuntimeHostV01.Active.TryGetAssetOverrideBytes(ArenaModDomainV01.Textures, name, out byte[] bytes, out _))
            {
                return true;
            }
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
                hideFlags = HideFlags.DontSave
            };
            if (!tex.LoadImage(bytes, markNonReadable: false))
            {
                ModEntry.Log($"override PNG decode failed: {name}");
                return true;
            }
            ModEntry.Log($"ui image {name} replaced ({tex.width}x{tex.height})");
            imageCache[name] = tex;
            __result = tex;
            return false;
        }

        /// <summary>Centre the Hangul cell on the Arena font box (rounding down, so taller glyphs grow upward).</summary>
        private static int VerticalOffset(int fontHeight, int cellHeight)
        {
            return (int)Math.Floor((fontHeight - cellHeight) / 2.0);
        }
    }
}
